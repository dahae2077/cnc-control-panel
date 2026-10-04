/*
 * TrinamicViewModel.cs - part of ioSender UI library
 *
 * Trinamic motor-driver tuning ViewModel for Phase 3 XL.
 * Placeholder UI for future implementation.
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
/// Trinamic motor-driver tuner ViewModel for Phase 3 XL.
/// Provides axis selection and placeholder data for future
/// stallGuard / coolStep tuning via <see cref="IGrblProtocol"/>.
/// </summary>
public partial class TrinamicViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    public TrinamicViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    // ── Visibility ──────────────────────────────────────

    /// <summary>Toggle panel visibility from the parent layout.</summary>
    [ObservableProperty]
    private bool _isVisible;

    // ── Axis selection ──────────────────────────────────

    [ObservableProperty]
    private bool _axisX = true;

    [ObservableProperty]
    private bool _axisY;

    [ObservableProperty]
    private bool _axisZ;

    [ObservableProperty]
    private bool _axisA;

    [ObservableProperty]
    private bool _axisB;

    [ObservableProperty]
    private bool _axisC;

    // ── Placeholder data ────────────────────────────────

    /// <summary>StallGuard value placeholder (future firmware integration).</summary>
    [ObservableProperty]
    private double _stallValue;

    /// <summary>Axis load placeholder (future firmware integration).</summary>
    [ObservableProperty]
    private double _axisLoad;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Future expansion point: load Trinamic tuning data from the controller.
    /// </summary>
    [RelayCommand]
    private async Task LoadDataAsync(CancellationToken ct)
    {
        // Future: send Trinamic-specific request commands via _grbl
        await Task.CompletedTask;
    }
}
