/*
 * StepperCalibrationViewModel.cs - part of ioSender UI library
 *
 * Stepper motor calibration wizard ViewModel for Phase 3 XL.
 * Guides the user through a 7-step calibration procedure
 * (move / measure / save) via <see cref="IGrblProtocol"/>.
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

namespace GrblPilot.UI.Features.ToolWindows;

/// <summary>
/// Stepper motor calibration wizard ViewModel for Phase 3 XL.
/// Walks through a 7-step calibration sequence: select axis,
/// jog positive/negative, measure actual travel, and save
/// the correction factor.
/// </summary>
public partial class StepperCalibrationViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    public StepperCalibrationViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    // ── Visibility ──────────────────────────────────────

    /// <summary>Toggle panel visibility from the parent layout.</summary>
    [ObservableProperty]
    private bool _isVisible;

    // ── Axis selection ──────────────────────────────────

    /// <summary>Available axes for the ComboBox.</summary>
    public List<string> Axes { get; } =
    [
        "X", "Y", "Z", "A", "B", "C"
    ];

    /// <summary>Currently selected axis (default "X").</summary>
    [ObservableProperty]
    private string _selectedAxis = "X";

    // ── Calibration data ────────────────────────────────

    /// <summary>Commanded move distance (mm).</summary>
    [ObservableProperty]
    private double _distance;

    /// <summary>Measured actual travel distance (mm).</summary>
    [ObservableProperty]
    private double _measuredDistance;

    /// <summary>
    /// Current wizard step (1–7).
    /// Step 1: select axis, Step 2: Go +, Step 3: measure,
    /// Step 4: Go -, Step 5: measure, Step 6: review, Step 7: save.
    /// </summary>
    [ObservableProperty]
    private int _currentStep = 1;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Jog the selected axis in the positive direction by <see cref="Distance"/>.
    /// Placeholder for future firmware integration.
    /// </summary>
    [RelayCommand]
    private async Task GoPositiveAsync(CancellationToken ct)
    {
        // Future: _grbl.SendLineAsync($"$J=G91 {SelectedAxis}{Distance} F500", ct);
        await Task.CompletedTask;
    }

    /// <summary>
    /// Jog the selected axis in the negative direction by <see cref="Distance"/>.
    /// Placeholder for future firmware integration.
    /// </summary>
    [RelayCommand]
    private async Task GoNegativeAsync(CancellationToken ct)
    {
        // Future: _grbl.SendLineAsync($"$J=G91 {SelectedAxis}-{Distance} F500", ct);
        await Task.CompletedTask;
    }

    /// <summary>
    /// Save the calibration correction factor and advance to the next step.
    /// Placeholder for future firmware integration.
    /// </summary>
    [RelayCommand]
    private async Task SaveAsync(CancellationToken ct)
    {
        // Future: persist correction via _grbl
        await Task.CompletedTask;
    }
}
