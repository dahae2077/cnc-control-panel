/*
 * MachineModelUpdater.cs - part of ioSender Core library
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Machine;

/// <summary>
/// Fills <see cref="IMachineState"/> with what the controller reports, so anything that reads
/// the machine model — the NGC expression evaluator (<c>#5001</c>, <c>#5220</c>), the viewer's
/// tool marker and work envelope — sees the real machine instead of a zeroed model.
/// </summary>
public interface IMachineModelUpdater
{
    /// <summary>
    /// Read the settings that describe the machine's reach (the travel limits) and record them.
    /// </summary>
    /// <returns>True when the controller answered.</returns>
    Task<bool> RefreshTravelAsync(CancellationToken ct = default);
}

/// <summary>
/// Default <see cref="IMachineModelUpdater"/>: subscribes to status reports and reads the travel
/// limits once the machine starts talking.
/// </summary>
/// <remarks>
/// <para>
/// A status report carries the positions, the active work coordinate system, the coolant and
/// spindle outputs and the overrides, which is what this mirror needs to stay current. Modal state
/// a report does not carry (motion mode, plane, units, distance mode) is left to whoever runs a
/// program.
/// </para>
/// <para>
/// The travel limits only exist in the settings, so they are read once per connection: the first
/// status report after connecting triggers it. The setting ids are Grbl's — a custom protocol that
/// numbers them differently would put its own ids here (see <see cref="TravelSettingIds"/>).
/// </para>
/// </remarks>
public sealed class MachineModelUpdater : IMachineModelUpdater, IDisposable
{
    /// <summary>Setting ids of the X/Y/Z travel limits.</summary>
    private static readonly int[] TravelSettingIds = [130, 131, 132];

    /// <summary>Setting ids of the X/Y/Z maximum feed rates (mm/min).</summary>
    private static readonly int[] MaxRateSettingIds = [110, 111, 112];

    /// <summary>Setting id of the minimum spindle speed.</summary>
    private const int SpindleMinRpmSettingId = 31;

    /// <summary>Setting id of the maximum spindle speed.</summary>
    private const int SpindleMaxRpmSettingId = 30;

    private readonly IControllerProtocol _controller;
    private readonly IControllerSettings _settings;
    private readonly IMachineState _state;
    private readonly IJobRunner _jobs;
    private readonly IWorkOffsetSource _workOffsets;

    private bool _travelRequested;

    public MachineModelUpdater(IControllerProtocol controller, IControllerSettings settings,
                               IMachineState state, IJobRunner jobs, IWorkOffsetSource workOffsets)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        _workOffsets = workOffsets ?? throw new ArgumentNullException(nameof(workOffsets));

        _controller.StateChanged += OnStatusReportReceived;

        // A program's own G38.2 probe reports [PRB:…] the same way the probing panel's does, and
        // [PRB:…] arrives on its own line rather than in a status report. Listening here is what
        // lets #5061..#5070 answer with the probe that actually ran.
        _controller.ProbeCompleted += OnProbeCompleted;
    }

    /// <summary>Record the position and outcome of a probe the controller reported.</summary>
    private void OnProbeCompleted(object? sender, string report)
    {
        // The controller's own line, read by the same reader the probing panel uses, so there is one
        // interpretation of the format.
        Probing.ProbeResult probe = Probing.ProbeResult.FromReport(report);

        // A report that cannot be read says nothing about where the probe stopped; it must not clear
        // a result an earlier probe did establish.
        if (probe.Outcome != Probing.ProbeOutcome.Aborted)
            _state.SetProbeResult(probe.Position, probe.Success);
    }

    /// <inheritdoc/>
    public async Task<bool> RefreshTravelAsync(CancellationToken ct = default)
    {
        IReadOnlyList<ControllerSetting> settings;

        try
        {
            settings = await _settings.LoadSettingsAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            // A machine that will not answer keeps the limits it had; the viewer simply does not
            // draw an envelope.
            return false;
        }

        ApplyTravel(settings);
        ApplySpindle(settings);
        ApplyMaxFeedRate(settings);
        return true;
    }

    /// <summary>Record travel limits from a settings list the caller already has.</summary>
    /// <remarks>
    /// The settings panel loads the same list; <c>IControllerSettings.LoadSettingsAsync</c> asks the
    /// controller once per link and shares the answer, so either side can hand its list over
    /// without another exchange.
    /// </remarks>
    public void ApplyTravel(IReadOnlyList<ControllerSetting> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var travel = new Point6D();

        if (TryReadSetting(settings, TravelSettingIds[0], out double x))
            travel.X = x;

        if (TryReadSetting(settings, TravelSettingIds[1], out double y))
            travel.Y = y;

        if (TryReadSetting(settings, TravelSettingIds[2], out double z))
            travel.Z = z;

        if (travel.X <= 0d && travel.Y <= 0d && travel.Z <= 0d)
            return;

        _state.SetMaxTravel(travel);
        _travelRequested = true;
    }

    /// <summary>Record the spindle speed range from a settings list.</summary>
    /// <remarks>
    /// A controller that leaves the maximum at 0 has no variable spindle speed to scale against, so
    /// the range is left alone and the panel's slider falls back to a plain number entry.
    /// </remarks>
    private void ApplySpindle(IReadOnlyList<ControllerSetting> settings)
    {
        if (!TryReadSetting(settings, SpindleMaxRpmSettingId, out double max) || max <= 0d)
            return;

        TryReadSetting(settings, SpindleMinRpmSettingId, out double min);

        _state.SetSpindleRange(Math.Max(0d, min), max);
    }

    /// <summary>Record the maximum axis feed rate from a settings list.</summary>
    private void ApplyMaxFeedRate(IReadOnlyList<ControllerSetting> settings)
    {
        double max = 0d;
        foreach (int id in MaxRateSettingIds)
        {
            if (TryReadSetting(settings, id, out double rate) && rate > max)
                max = rate;
        }

        if (max > 0d)
            _state.SetMaxFeedRate(max);
    }

    /// <summary>Read a numeric setting, false when it is missing or not a number.</summary>
    private static bool TryReadSetting(IReadOnlyList<ControllerSetting> settings, int id,
                                       out double value)
    {
        value = 0d;

        ControllerSetting? setting = settings.FirstOrDefault(s => s.Id == id);

        return setting != null && double.TryParse(setting.Value,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Mirror a status report into the machine model.</summary>
    private void OnStatusReportReceived(object? sender, ControllerState report)
    {
        _state.SetMachinePosition(report.MachinePosition);
        _state.SetFeedRate(report.FeedRate);
        _state.SetSpindleRPM(report.SpindleRPM);
        _state.SetOverrides(report.FeedOverride, report.SpindleOverride);

        // A controller that stops on its own reports Hold (feed hold) or Door (safety door); the
        // hold input is the other way the same thing shows up.
        _state.SetFeedHold(report.IsMotionHeld || report.InputSignals.HasFlag(Signals.Hold));

        // The homed flag and the axes mask it came with: a program can gate on #<_homed_state>,
        // so what the controller reported has to reach the model the evaluator reads.
        _state.SetHomed(report.HomedState, report.HomedAxes);

        // Which tool is loaded. #5400 and #<_current_tool> read it, and the controller reports it
        // in every status report.
        _state.SetCurrentTool(report.ToolNumber);

        // The code it reported the tool under, which #<_selected_tool> asks for. A controller that
        // only numbers its tools reports the number here as well.
        _state.SetToolCode(report.ToolCode);

        _state.SetSpindleState(report.SpindleState switch
        {
            'S' => SpindleState.CW,
            'C' => SpindleState.CCW,
            _ => SpindleState.Off
        });

        _state.SetCoolantState((report.Mist ? CoolantState.Mist : CoolantState.Off)
                             | (report.Flood ? CoolantState.Flood : CoolantState.Off));

        ApplyActiveCoordinateSystem(report.WorkCoordinateSystem);
        ApplyToolOffset(report);

        // The travel limits are not in a status report; ask for them once, after a report proves
        // the controller is talking. Never while a program runs: the settings commands answer with
        // "ok" as well, and a job streaming at the same time reads those as the acknowledgements
        // of its own lines and desynchronises.
        if (!_travelRequested && !HasTravel() && _jobs.State == JobState.Idle)
        {
            _travelRequested = true;
            _ = RefreshTravelAsync();
        }
    }

    /// <summary>True once the travel limits are known.</summary>
    private bool HasTravel() =>
        _state.MaxTravel.X > 0d || _state.MaxTravel.Y > 0d || _state.MaxTravel.Z > 0d;

    /// <summary>
    /// Record the tool length offset the controller has in force, derived from the work coordinate
    /// offset it reports.
    /// </summary>
    /// <remarks>
    /// A status report carries no tool offset of its own — only its sum with the work offsets
    /// (<c>agent/specs/grblhal-protocol.md</c> §5.5:
    /// <c>WCO = CoordinateSystemOrigin + G92Offset + ToolOffset</c>). What a <c>G43</c> applied is
    /// therefore the part of the reported WCO that is neither the active system's origin nor the
    /// G92 offset. Without the origins — the <c>$#</c> response the offsets panel reads — that
    /// arithmetic would report a whole work offset as a tool offset, so nothing is derived until
    /// they are in.
    /// </remarks>
    private void ApplyToolOffset(ControllerState report)
    {
        if (!report.HasWorkCoordinateOffset || !_workOffsets.HasOffsets)
            return;

        int system = WorkCoordinateSystems.IndexOf(report.WorkCoordinateSystem);

        // A report that names no system (the simulator's carries no WCS field) leaves the origin to
        // be read for the system the model knows it is in: the sum was built from that one's origin.
        if (system == 0)
            system = WorkCoordinateSystems.IndexOfMachineId(_state.ActiveCoordinateSystem.Id);

        Point3D origin = _workOffsets.GetOffset(system);
        Point6D g92 = _state.GetG92Offset();
        Point6D wco = report.WorkCoordinateOffset;

        _state.SetToolOffset(new Point6D
        {
            X = wco.X - origin.X - g92.X,
            Y = wco.Y - origin.Y - g92.Y,
            Z = wco.Z - origin.Z - g92.Z
        });
    }

    /// <summary>Record which work coordinate system the controller is in (a "G54" style code).</summary>
    private void ApplyActiveCoordinateSystem(string code)
    {
        int system = WorkCoordinateSystems.IndexOf(code);

        // G28/G30 are positions and G92 is an offset: a controller reporting one of those is not
        // naming the system a program is in.
        if (system == 0)
            return;

        int id = WorkCoordinateSystems.MachineId(system);

        if (_state.ActiveCoordinateSystem.Id == id)
            return;

        _state.SetActiveCoordinateSystem(new CoordinateSystem { Id = id, Code = code });
    }

    public void Dispose()
    {
        _controller.StateChanged -= OnStatusReportReceived;
        _controller.ProbeCompleted -= OnProbeCompleted;
    }
}
