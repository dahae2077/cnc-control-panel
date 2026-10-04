/*
 * PIDLogViewModel.cs - part of ioSender UI library
 *
 * PID tuner / log ViewModel for Phase 3 XL.
 * Captures and displays PID error, target, and actual values.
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
/// PID tuner / log ViewModel for Phase 3 XL.
/// Displays target, error, and actual values with an
/// adjustable error scale slider.  Future firmware
/// integration will stream PID data via <see cref="IGrblProtocol"/>.
/// </summary>
public partial class PIDLogViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    public PIDLogViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    // ── Visibility ──────────────────────────────────────

    /// <summary>Toggle panel visibility from the parent layout.</summary>
    [ObservableProperty]
    private bool _isVisible;

    // ── Error scale ─────────────────────────────────────

    /// <summary>
    /// Scale factor for the error graph (0–5, default 1).
    /// </summary>
    [ObservableProperty]
    private double _errorScale = 1.0;

    // ── Data strings ────────────────────────────────────

    /// <summary>Target setpoint string (future PID data).</summary>
    [ObservableProperty]
    private string _target = string.Empty;

    /// <summary>Error value string (future PID data).</summary>
    [ObservableProperty]
    private string _error = string.Empty;

    /// <summary>Actual position/value string (future PID data).</summary>
    [ObservableProperty]
    private string _actual = string.Empty;

    // ── Commands ────────────────────────────────────────

    /// <summary>
    /// Future expansion point: collect PID data from the controller.
    /// </summary>
    [RelayCommand]
    private async Task GetDataAsync(CancellationToken ct)
    {
        // Future: poll PID values via _grbl
        await Task.CompletedTask;
    }
}
