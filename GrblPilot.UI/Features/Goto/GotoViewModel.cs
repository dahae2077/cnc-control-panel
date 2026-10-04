/*
 * GotoViewModel.cs - part of ioSender UI library
 *
 * Goto control ViewModel for G28/G30 return and coordinate-system move.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Grbl;

using GrblPilot.UI.Features.MachineStatus;

namespace GrblPilot.UI.Features.Goto;

/// <summary>
/// Goto control — G28/G30 predefined-position return and G54–G59
/// work-coordinate-system rapid moves via <see cref="IGrblProtocol"/>.
/// </summary>
public partial class GotoViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    public GotoViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    // ── Coordinate system ───────────────────────────────

    /// <summary>Currently selected work coordinate system (G54–G59).</summary>
    [ObservableProperty]
    private string _selectedCoordinateSystem = "G54";

    /// <summary>Available coordinate systems for the ComboBox.</summary>
    public List<string> CoordinateSystems { get; } =
    [
        "G54", "G55", "G56", "G57", "G58", "G59"
    ];

    // ── State flags (set by parent / StatusViewModel) ───

    /// <summary>
    /// True when the machine has been homed.
    /// Defaults to true so the UI is usable before the first status report.
    /// </summary>
    [ObservableProperty]
    private bool _isHomed = true;

    /// <summary>
    /// True when a job is currently running.
    /// When set, the entire goto panel should be disabled.
    /// </summary>
    [ObservableProperty]
    private bool _isJobRunning;

    // ── Commands ────────────────────────────────────────

    /// <summary>Move to predefined position 1 (G28).</summary>
    [RelayCommand]
    private async Task GotoG28Async(CancellationToken ct)
    {
        await _grbl.SendLineAsync("G28", ct);
    }

    /// <summary>Move to predefined position 2 (G30).</summary>
    [RelayCommand]
    private async Task GotoG30Async(CancellationToken ct)
    {
        await _grbl.SendLineAsync("G30", ct);
    }

    /// <summary>
    /// Rapid-move to the origin of the selected coordinate system.
    /// Sends "G90 {CS} X0 Y0" followed by a trailing "G90" to stay in absolute mode.
    /// </summary>
    [RelayCommand]
    private async Task GotoSelectedAsync(CancellationToken ct)
    {
        await _grbl.SendLineAsync($"G90 {SelectedCoordinateSystem} X0 Y0", ct);
        await _grbl.SendLineAsync("G90", ct);
    }
}
