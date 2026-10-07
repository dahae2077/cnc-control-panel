/*
 * MachineModelUpdater.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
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
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;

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
/// A status report carries the positions, the active work coordinate system and the coolant and
/// spindle outputs, which is what this mirror needs to stay current. Modal state a report does
/// not carry (motion mode, plane, units, distance mode) is left to whoever runs a program.
/// </para>
/// <para>
/// The travel limits only exist in the settings (<c>$130</c>–<c>$132</c>), so they are read once
/// per connection: the first status report after connecting triggers it.
/// </para>
/// </remarks>
public sealed class MachineModelUpdater : IMachineModelUpdater, IDisposable
{
    /// <summary>Setting ids of the X/Y/Z travel limits.</summary>
    private static readonly int[] TravelSettingIds = [130, 131, 132];

    /// <summary>Setting id of the minimum spindle speed (<c>$31</c>).</summary>
    private const int SpindleMinRpmSettingId = 31;

    /// <summary>Setting id of the maximum spindle speed (<c>$30</c>).</summary>
    private const int SpindleMaxRpmSettingId = 30;

    private readonly IGrblProtocol _grbl;
    private readonly IMachineState _state;
    private readonly IJobRunner _jobs;

    private bool _travelRequested;

    public MachineModelUpdater(IGrblProtocol grbl, IMachineState state, IJobRunner jobs)
    {
        _grbl = grbl ?? throw new ArgumentNullException(nameof(grbl));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));

        _grbl.StatusReportReceived += OnStatusReportReceived;
    }

    /// <inheritdoc/>
    public async Task<bool> RefreshTravelAsync(CancellationToken ct = default)
    {
        IReadOnlyList<GrblSettingDetail> settings;

        try
        {
            settings = await _grbl.LoadSettingsAsync(ct).ConfigureAwait(false);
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
        return true;
    }

    /// <summary>Record travel limits from a settings list the caller already has.</summary>
    /// <remarks>
    /// The settings panel loads the same list; <c>IGrblProtocol.LoadSettingsAsync</c> asks the
    /// controller once per link and shares the answer, so either side can hand its list over
    /// without another exchange.
    /// </remarks>
    public void ApplyTravel(IReadOnlyList<GrblSettingDetail> settings)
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
    /// A controller that leaves <c>$30</c> at 0 has no variable spindle speed to scale against, so
    /// the range is left alone and the panel's slider falls back to a plain number entry.
    /// </remarks>
    private void ApplySpindle(IReadOnlyList<GrblSettingDetail> settings)
    {
        if (!TryReadSetting(settings, SpindleMaxRpmSettingId, out double max) || max <= 0d)
            return;

        TryReadSetting(settings, SpindleMinRpmSettingId, out double min);

        _state.SetSpindleRange(Math.Max(0d, min), max);
    }

    /// <summary>Read a numeric setting, false when it is missing or not a number.</summary>
    private static bool TryReadSetting(IReadOnlyList<GrblSettingDetail> settings, int id,
                                       out double value)
    {
        value = 0d;

        GrblSettingDetail? setting = settings.FirstOrDefault(s => s.Id == id);

        return setting != null && double.TryParse(setting.Value,
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Mirror a status report into the machine model.</summary>
    private void OnStatusReportReceived(object? sender, GrblStateReport report)
    {
        _state.SetMachinePosition(report.MachinePosition);

        _state.SetSpindleState(report.SpindleState switch
        {
            'S' => SpindleState.CW,
            'C' => SpindleState.CCW,
            _ => SpindleState.Off
        });

        _state.SetCoolantState((report.Mist ? CoolantState.Mist : CoolantState.Off)
                             | (report.Flood ? CoolantState.Flood : CoolantState.Off));

        ApplyActiveCoordinateSystem(report.WorkCoordinateSystem);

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

    /// <summary>Record which work coordinate system the controller is in (a "G54" style code).</summary>
    private void ApplyActiveCoordinateSystem(string code)
    {
        if (string.IsNullOrEmpty(code) || code.Length < 2 || (code[0] != 'G' && code[0] != 'g'))
            return;

        if (!int.TryParse(code[1..], out int id) || id < 54 || id > 59)
            return;

        if (_state.ActiveCoordinateSystem.Id == id)
            return;

        _state.SetActiveCoordinateSystem(new CoordinateSystem { Id = id, Code = code });
    }

    public void Dispose() => _grbl.StatusReportReceived -= OnStatusReportReceived;
}
