/*
 * OffsetViewModel.cs - part of ioSender UI library
 *
 * Work coordinate offset display / edit ViewModel.
 * Supports G54–G59, G92, G28, G30 coordinate systems.
 *
 * v0.01 / 2025-08-01 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UI.Features.Offsets;

/// <summary>
/// View and edit Grbl work coordinate offsets:
/// G54–G59 (work coordinate systems 1–6),
/// G28 / G30 (predefined positions),
/// and G92 (temporary offset).
/// Communicates via <see cref="IGrblProtocol"/>; the live work position is read
/// from <see cref="GrblStateReport"/> pushes.
/// </summary>
public partial class OffsetViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;
    private readonly WorkOffsetSource _workOffsets;
    private readonly IMachineState _machine;

    /// <summary>
    /// Reports arrive on the link's receive thread; the mirrored position is only ever changed
    /// through this, so the UI thread owns it.
    /// </summary>
    private readonly IUiDispatcher _dispatcher;

    public OffsetViewModel(IGrblProtocol grbl, WorkOffsetSource workOffsets, IMachineState machine,
                           IUiDispatcher? dispatcher = null)
    {
        _grbl = grbl;
        _workOffsets = workOffsets;
        _machine = machine;

        // Applied straight away when no UI framework registered one (unit tests, headless services).
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        // Keep the read-only "현재 위치" panel in sync with status reports.
        _grbl.StatusReportReceived += (_, report) => OnStatusReportReceived(report);
    }

    // ── Coordinate system selection ─────────────────────

    /// <summary>Available coordinate system codes.</summary>
    public static ReadOnlyCollection<string> CoordinateSystems { get; } = new(
        ["G54", "G55", "G56", "G57", "G58", "G59", "G28", "G30", "G92"]);

    /// <summary>Corresponding P argument for G10 L2 (G54–G59 use 1–6; -1 for others).</summary>
    private static readonly IReadOnlyDictionary<string, int> _g10PArg = new Dictionary<string, int>
    {
        ["G54"] = 1, ["G55"] = 2, ["G56"] = 3,
        ["G57"] = 4, ["G58"] = 5, ["G59"] = 6,
        // G28/G30 use G10 L20; G92 uses G92 directly
    };

    /// <summary>Friendly display names shown in the offsets header.</summary>
    private static readonly IReadOnlyDictionary<string, string> _displayNames = new Dictionary<string, string>
    {
        ["G54"] = "G54 — 작업 좌표계 1",
        ["G55"] = "G55 — 작업 좌표계 2",
        ["G56"] = "G56 — 작업 좌표계 3",
        ["G57"] = "G57 — 작업 좌표계 4",
        ["G58"] = "G58 — 작업 좌표계 5",
        ["G59"] = "G59 — 작업 좌표계 6",
        ["G28"] = "G28 — 사전 설정 위치 1",
        ["G30"] = "G30 — 사전 설정 위치 2",
        ["G92"] = "G92 — 임시 오프셋",
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedOffsetName))]
    private string _selectedCoordinateSystem = "G54";

    /// <summary>Display name of the currently selected coordinate system.</summary>
    public string SelectedOffsetName =>
        _displayNames.TryGetValue(SelectedCoordinateSystem, out var name)
            ? name
            : SelectedCoordinateSystem;

    // ── Offset values (individual axes for XAML binding) ─

    [ObservableProperty]
    private double _offsetX;

    [ObservableProperty]
    private double _offsetY;

    [ObservableProperty]
    private double _offsetZ;

    [ObservableProperty]
    private double _offsetA;

    // ── Live work position (read-only display) ──────────

    [ObservableProperty]
    private double _currentX;

    [ObservableProperty]
    private double _currentY;

    [ObservableProperty]
    private double _currentZ;

    [ObservableProperty]
    private double _currentA;

    // ── Cached full offsets per coordinate system ────────

    private readonly Dictionary<string, Point6D> _offsets = new()
    {
        ["G54"] = new Point6D(),
        ["G55"] = new Point6D(),
        ["G56"] = new Point6D(),
        ["G57"] = new Point6D(),
        ["G58"] = new Point6D(),
        ["G59"] = new Point6D(),
        ["G28"] = new Point6D(),
        ["G30"] = new Point6D(),
        ["G92"] = new Point6D(),
    };

    // ── Status ───────────────────────────────────────────

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    // ── Selection changed handler ────────────────────────

    /// <summary>
    /// When the user picks a different coordinate system, populate
    /// OffsetX/Y/Z/A from the cached offset values.
    /// </summary>
    partial void OnSelectedCoordinateSystemChanged(string value) => ApplyCachedOffset(value);

    // ── Commands ─────────────────────────────────────────

    /// <summary>
    /// Select a coordinate system. Bound to the G54…G92 toolbar buttons,
    /// which pass the code as <see cref="System.Windows.Input.ICommand"/> parameter.
    /// </summary>
    [RelayCommand]
    private void SelectOffset(string? coordinateSystem)
    {
        if (!string.IsNullOrEmpty(coordinateSystem) && _offsets.ContainsKey(coordinateSystem))
            SelectedCoordinateSystem = coordinateSystem;
    }

    /// <summary>Discard pending edits and restore the cached offset values.</summary>
    [RelayCommand]
    private void CancelOffset()
    {
        ApplyCachedOffset(SelectedCoordinateSystem);
        StatusMessage = $"{SelectedCoordinateSystem} 편집을 취소했습니다.";
    }

    /// <summary>Copy the live work position into the editable offset fields.</summary>
    [RelayCommand]
    private void SetToCurrent()
    {
        OffsetX = CurrentX;
        OffsetY = CurrentY;
        OffsetZ = CurrentZ;
        OffsetA = CurrentA;
        StatusMessage = "현재 위치를 오프셋 값으로 복사했습니다.";
    }

    // ── Load offset command ──────────────────────────────

    /// <summary>
    /// Load all coordinate system offsets from the controller via $#.
    /// Parses the response and updates the per-system caches as well as
    /// the currently displayed offset values.
    /// </summary>
    [RelayCommand]
    private async Task LoadOffsetAsync(CancellationToken ct)
    {
        IsLoading = true;
        StatusMessage = "Loading offsets...";

        try
        {
            string response = await _grbl.SendAndWaitAsync(GrblConstants.CMD_GETNGCPARAMETERS, ct);
            ParseOffsets(response);

            // Refresh the display for the currently selected system
            ApplyCachedOffset(SelectedCoordinateSystem);

            StatusMessage = "Offsets loaded.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Load cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Load error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Save offset command ──────────────────────────────

    /// <summary>
    /// Save the current OffsetX/Y/Z/A values to the controller for the
    /// selected coordinate system.
    /// G54–G59 → G10 L2 P{1..6} X.. Y.. Z.. A..
    /// G28/G30 → G10 L20 P{0|1} X.. Y.. Z.. A..
    /// G92     → G92 X.. Y.. Z.. A..
    /// </summary>
    [RelayCommand]
    private async Task SaveOffsetAsync(CancellationToken ct)
    {
        string cs = SelectedCoordinateSystem;
        string gcodeLine = BuildSaveCommand(cs);

        if (string.IsNullOrEmpty(gcodeLine))
        {
            StatusMessage = $"Cannot save to {cs}: unknown coordinate system.";
            return;
        }

        IsLoading = true;
        StatusMessage = $"Saving offset to {cs}...";

        try
        {
            await _grbl.SendLineAsync(gcodeLine, ct);

            // Update the local cache
            if (_offsets.TryGetValue(cs, out var pt))
            {
                pt.X = OffsetX;
                pt.Y = OffsetY;
                pt.Z = OffsetZ;
                pt.A = OffsetA;
                _offsets[cs] = pt;
            }

            StatusMessage = $"{cs} offset saved.";
        }
        catch (OperationCanceledException)
        {
            StatusMessage = "Save cancelled.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Save error: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    // ── Internal helpers ─────────────────────────────────

    /// <summary>Copy the cached offset of <paramref name="cs"/> into the editable fields.</summary>
    private void ApplyCachedOffset(string cs)
    {
        if (_offsets.TryGetValue(cs, out var pt))
        {
            OffsetX = pt.X;
            OffsetY = pt.Y;
            OffsetZ = pt.Z;
            OffsetA = pt.A;
        }
    }

    /// <summary>Mirror the live work position reported by the controller.</summary>
    public void OnStatusReportReceived(GrblStateReport report) =>
        _dispatcher.Post(() => ApplyStatusReport(report));

    /// <summary>The report applied to the read-only position fields, on the UI thread.</summary>
    private void ApplyStatusReport(GrblStateReport report)
    {
        var wp = report.ComputedWorkPosition;
        CurrentX = wp.X;
        CurrentY = wp.Y;
        CurrentZ = wp.Z;
        CurrentA = wp.A;
    }

    /// <summary>
    /// Build the GCode line to set an offset for the given coordinate system.
    /// </summary>
    private string BuildSaveCommand(string cs)
    {
        if (_g10PArg.TryGetValue(cs, out int p))
        {
            // G54–G59: G10 L2 P{1..6} X.. Y.. Z.. A..
            return $"G10 L2 P{p} X{OffsetX:F4} Y{OffsetY:F4} Z{OffsetZ:F4} A{OffsetA:F4}";
        }

        return cs switch
        {
            "G28" => $"G10 L20 P0 X{OffsetX:F4} Y{OffsetY:F4} Z{OffsetZ:F4} A{OffsetA:F4}",
            "G30" => $"G10 L20 P1 X{OffsetX:F4} Y{OffsetY:F4} Z{OffsetZ:F4} A{OffsetA:F4}",
            "G92" => $"G92 X{OffsetX:F4} Y{OffsetY:F4} Z{OffsetZ:F4} A{OffsetA:F4}",
            _ => string.Empty
        };
    }

    /// <summary>
    /// Parse the $# response into the <see cref="_offsets"/> dictionary.
    /// Example response lines:
    ///   [G54:0.000,0.000,0.000,0.000]
    ///   [G55:10.000,20.000,-5.000,0.000]
    ///   ...
    ///   [G28:0.000,0.000,0.000,0.000]
    ///   [G30:0.000,0.000,0.000,0.000]
    ///   [G92:0.000,0.000,0.000,0.000]
    /// </summary>
    /// <remarks>
    /// Everything the controller reported is handed on: the G54-G59 offsets and the G28/G30
    /// predefined positions go to the offset table the toolpath viewer and the NGC parameters
    /// read, and the G92 offset goes to the machine model, which is what <c>#5211</c> and the
    /// work-position readout are computed from.
    /// </remarks>
    public void ParseOffsets(string response)
    {
        if (string.IsNullOrWhiteSpace(response))
            return;

        // Each coordinate system entry looks like [G54:1.000,2.000,3.000,4.000]
        foreach (string line in response.Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries))
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith('[') || !trimmed.EndsWith(']'))
                continue;

            string inner = trimmed[1..^1]; // Remove [ ]
            int colon = inner.IndexOf(':');
            if (colon < 0)
                continue;

            string code = inner[..colon];
            string values = inner[(colon + 1)..];

            if (_offsets.TryGetValue(code, out var pt))
            {
                string[] parts = values.Split(',');
                if (parts.Length >= 1)
                    double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out pt.X);
                if (parts.Length >= 2)
                    double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out pt.Y);
                if (parts.Length >= 3)
                    double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out pt.Z);
                if (parts.Length >= 4)
                    double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out pt.A);

                _offsets[code] = pt;
            }
        }

        PublishOffsets();
    }

    /// <summary>
    /// Hand everything the controller reported to the parts of the app that read it: the G54-G59
    /// offsets and the G28/G30 predefined positions, which place a program in the frame the
    /// machine will actually cut it in, and the G92 offset, which the machine model owns.
    /// </summary>
    private void PublishOffsets()
    {
        for (int index = 0; index < 6; index++)
        {
            if (_offsets.TryGetValue(CoordinateSystems[index], out var pt))
                _workOffsets.SetOffset(index + 1, new Point3D(pt.X, pt.Y, pt.Z));
        }

        PublishPredefinedPosition("G28", 1);
        PublishPredefinedPosition("G30", 2);

        if (_offsets.TryGetValue("G92", out var g92))
        {
            _machine.SetG92Offset(new Point6D
            {
                X = g92.X,
                Y = g92.Y,
                Z = g92.Z,
                A = g92.A
            });
        }
    }

    /// <summary>Publish one of the G28/G30 return positions.</summary>
    private void PublishPredefinedPosition(string code, int index)
    {
        if (_offsets.TryGetValue(code, out var pt))
            _workOffsets.SetPredefinedPosition(index, new Point3D(pt.X, pt.Y, pt.Z));
    }
}