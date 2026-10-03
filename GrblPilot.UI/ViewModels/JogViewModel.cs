/*
 * JogViewModel.cs - part of ioSender UI library
 *
 * Jog control ViewModel for manual axis movement.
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

namespace GrblPilot.UI.ViewModels;

/// <summary>
/// Jog control — step distance selection, feed rate, per-axis jog commands.
/// Sends $J= GCode lines via <see cref="IGrblProtocol"/>.
/// </summary>
public partial class JogViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    /// <summary>Predefined jog step distances in mm.</summary>
    public static readonly double[] JogSteps = [0.001, 0.01, 0.1, 1.0, 10.0];

    /// <summary>Index into <see cref="JogSteps"/> or -1 for continuous jogging.</summary>
    public const int ContinuousIndex = -1;

    public JogViewModel(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    // ── Jog parameters ──────────────────────────────────

    [ObservableProperty]
    private int _jogStepIndex;

    [ObservableProperty]
    private double _jogFeedRate = 1000.0;

    [ObservableProperty]
    private bool _isJogging;

    [ObservableProperty]
    private string _jogAxis = string.Empty;

    /// <summary>Current step distance in mm, or 0 for continuous.</summary>
    public double CurrentStepDistance =>
        JogStepIndex >= 0 && JogStepIndex < JogSteps.Length
            ? JogSteps[JogStepIndex]
            : 0.0;

    /// <summary>True when continuous jog mode is selected.</summary>
    public bool IsContinuous => JogStepIndex == ContinuousIndex;

    // ── X axis ──────────────────────────────────────────

    [RelayCommand]
    private async Task JogXPlusAsync(CancellationToken ct)
    {
        await SendJogAsync("X", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogXMinusAsync(CancellationToken ct)
    {
        await SendJogAsync("X", positive: false, ct);
    }

    // ── Y axis ──────────────────────────────────────────

    [RelayCommand]
    private async Task JogYPlusAsync(CancellationToken ct)
    {
        await SendJogAsync("Y", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogYMinusAsync(CancellationToken ct)
    {
        await SendJogAsync("Y", positive: false, ct);
    }

    // ── Z axis ──────────────────────────────────────────

    [RelayCommand]
    private async Task JogZPlusAsync(CancellationToken ct)
    {
        await SendJogAsync("Z", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogZMinusAsync(CancellationToken ct)
    {
        await SendJogAsync("Z", positive: false, ct);
    }

    // ── A axis (rotary) ─────────────────────────────────

    [RelayCommand]
    private async Task JogAPlusAsync(CancellationToken ct)
    {
        await SendJogAsync("A", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogAMinusAsync(CancellationToken ct)
    {
        await SendJogAsync("A", positive: false, ct);
    }

    // ── Cancel ──────────────────────────────────────────

    [RelayCommand]
    private async Task JogCancelAsync(CancellationToken ct)
    {
        await _grbl.SendRealTimeCommandAsync(GrblConstants.CMD_JOG_CANCEL, ct);
        IsJogging = false;
        JogAxis = string.Empty;
    }

    // ── Internal ────────────────────────────────────────

    /// <summary>
    /// Build and send a $J= GCode jog command.
    /// Format: $J=G91 X10.000 F1000 (step) or $J=G91 X100 F1000 (continuous)
    /// </summary>
    private async Task SendJogAsync(string axis, bool positive, CancellationToken ct)
    {
        double distance = CurrentStepDistance;
        string sign = positive ? "" : "-";

        string jogLine;
        if (IsContinuous)
        {
            // Continuous jog: move a large distance, cancel with JogCancel
            jogLine = $"$J=G91 {axis}{sign}1000 F{JogFeedRate:F0}";
        }
        else
        {
            jogLine = $"$J=G91 {axis}{sign}{distance:F3} F{JogFeedRate:F0}";
        }

        JogAxis = axis;
        IsJogging = true;

        try
        {
            await _grbl.SendLineAsync(jogLine, ct);
        }
        finally
        {
            if (!IsContinuous)
            {
                IsJogging = false;
                JogAxis = string.Empty;
            }
        }
    }
}
