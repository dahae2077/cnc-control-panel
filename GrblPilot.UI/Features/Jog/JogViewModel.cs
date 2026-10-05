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

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Utilities;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Jog;

/// <summary>
/// Jog control — step distance selection, feed rate, per-axis jog commands.
/// Sends $J= GCode lines via <see cref="IGrblProtocol"/>.
/// <para>
/// Jogging is a press/release pair, not a click: holding <c>X+</c> in continuous mode keeps
/// the machine moving and releasing stops it, while a fixed step moves once per press no
/// matter how long the button (or key) is held. The stop of a continuous jog is a real-time
/// jog cancel, so it does not wait behind the planner queue.
/// </para>
/// </summary>
public partial class JogViewModel : ObservableObject
{
    private readonly IGrblProtocol _grbl;

    /// <summary>
    /// The machine's axis list, which decides whether the rotary pairs exist at all. It is the
    /// status ViewModel's because it describes the machine, not this panel.
    /// </summary>
    private readonly StatusViewModel _status;

    /// <summary>Predefined jog step distances in mm, in the order the step selector shows them.</summary>
    public static readonly double[] JogSteps = [0.001, 0.01, 0.1, 1.0, 10.0];

    /// <summary>
    /// Step selector index that means "move while held". The selector lists it first, so the
    /// index is the item order declared by <c>JogView.axaml</c> — see <see cref="JogStepIndex"/>.
    /// </summary>
    public const int ContinuousIndex = 0;

    /// <summary>
    /// Step selector index of "type the step yourself", listed after the presets. Its value comes
    /// from <see cref="CustomStepText"/> instead of <see cref="JogSteps"/>. Derived from
    /// <see cref="JogSteps"/>, so adding a preset moves it along with the selector.
    /// </summary>
    public static readonly int CustomStepIndex = JogSteps.Length + 1;

    /// <summary>
    /// Distance of a continuous jog, in mm. Its end is the jog cancel sent on release, not the
    /// distance, so it only has to outrun any axis' travel.
    /// </summary>
    private const double ContinuousJogDistance = 1000.0;

    /// <summary>Axes held down right now (mouse button or key), named like "X+" or "Z-".</summary>
    private readonly HashSet<string> _heldAxes = [];

    /// <summary>
    /// The only constructor. <paramref name="grbl"/> is the protocol service — the ViewModel
    /// never opens a stream itself, so tests can substitute the protocol.
    /// <paramref name="status"/> owns the machine's axis list, which decides which rotary pairs the
    /// panel lays out.
    /// </summary>
    public JogViewModel(IGrblProtocol grbl, StatusViewModel status)
    {
        _grbl = grbl;
        _status = status;

        // Which axes a machine has belongs to the machine, not to this panel: StatusViewModel reads
        // it out of the handshake. Re-publish its changes so the A/B/C rows follow (AxisAVisible).
        status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(StatusViewModel.ReportedAxes))
                return;

            OnPropertyChanged(nameof(AxisAVisible));
            OnPropertyChanged(nameof(AxisBVisible));
            OnPropertyChanged(nameof(AxisCVisible));
        };
    }

    // ── Jog parameters ──────────────────────────────────

    /// <summary>
    /// Index into the step selector: <see cref="ContinuousIndex"/> for continuous jogging,
    /// <see cref="CustomStepIndex"/> for a step the operator typed, otherwise the position of the
    /// distance in <see cref="JogSteps"/> plus one.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CurrentStepDistance))]
    [NotifyPropertyChangedFor(nameof(IsContinuous))]
    [NotifyPropertyChangedFor(nameof(IsCustomStep))]
    [NotifyPropertyChangedFor(nameof(IsStepUsable))]
    [NotifyPropertyChangedFor(nameof(StepText))]
    private int _jogStepIndex = 1;

    /// <summary>
    /// The step the operator typed for <see cref="CustomStepIndex"/>, held as text: a half-typed
    /// number ("0.") belongs in the box, and a step that cannot be used has to be visible as such
    /// rather than silently falling back to an old value. See <see cref="CustomStep"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomStep))]
    [NotifyPropertyChangedFor(nameof(CurrentStepDistance))]
    [NotifyPropertyChangedFor(nameof(IsStepUsable))]
    [NotifyPropertyChangedFor(nameof(StepText))]
    private string _customStepText = "0.5";

    [ObservableProperty]
    private double _jogFeedRate = 1000.0;

    [ObservableProperty]
    private bool _isJogging;

    [ObservableProperty]
    private string _jogAxis = string.Empty;

    /// <summary>Current step distance in mm, or 0 for continuous.</summary>
    public double CurrentStepDistance =>
        IsContinuous ? 0.0
        : IsCustomStep ? CustomStep
        : JogStepIndex >= 1 && JogStepIndex <= JogSteps.Length ? JogSteps[JogStepIndex - 1]
        : 0.0;

    /// <summary>True when continuous jog mode is selected.</summary>
    public bool IsContinuous => JogStepIndex == ContinuousIndex;

    /// <summary>True when the step is the one the operator typed.</summary>
    public bool IsCustomStep => JogStepIndex == CustomStepIndex;

    /// <summary>
    /// The typed step in mm, or 0 while the box does not hold a number the machine can move by.
    /// A step has to be positive: which way to go is the button's job, not the sign's.
    /// </summary>
    public double CustomStep =>
        double.TryParse(CustomStepText, NumberStyles.Float, CultureInfo.CurrentCulture, out double mm) && mm > 0
            ? mm
            : 0.0;

    /// <summary>
    /// False while the selected step cannot move the machine — an empty or non-positive custom
    /// value. The jog buttons are disabled with it, so nothing is sent that would do nothing.
    /// </summary>
    public bool IsStepUsable => IsContinuous || CurrentStepDistance > 0;

    /// <summary>
    /// Selected step for the status bar. Continuous jogging has no distance to show, so the
    /// wording for it lives in the localized resources instead of here.
    /// </summary>
    public string StepText => $"{CurrentStepDistance:0.###} mm";

    // ── Which axes the machine has ──────────────────────

    /// <remarks>
    /// A pair exists only for an axis the machine actually has: the missing ones are
    /// <see cref="Visibility.Collapsed"/>, not merely hidden, so they take up no room at all. The
    /// list comes from the controller's handshake (<see cref="StatusViewModel.ReportedAxes"/>), so an
    /// unanswered — or axis-less — handshake leaves the whole rotary block out of the panel.
    /// </remarks>
    public bool AxisAVisible => _status.HasAxisA;

    /// <inheritdoc cref="AxisAVisible" />
    public bool AxisBVisible => _status.HasAxisB;

    /// <inheritdoc cref="AxisAVisible" />
    public bool AxisCVisible => _status.HasAxisC;

    // ── X axis ──────────────────────────────────────────

    [RelayCommand]
    private async Task JogXPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("X", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogXMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("X", positive: false, ct);
    }

    // ── Y axis ──────────────────────────────────────────

    [RelayCommand]
    private async Task JogYPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("Y", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogYMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("Y", positive: false, ct);
    }

    // ── Z axis ──────────────────────────────────────────

    [RelayCommand]
    private async Task JogZPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("Z", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogZMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("Z", positive: false, ct);
    }

    // ── A axis (rotary) ─────────────────────────────────

    [RelayCommand]
    private async Task JogAPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("A", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogAMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("A", positive: false, ct);
    }

    // ── B axis (rotary) ─────────────────────────────────

    [RelayCommand]
    private async Task JogBPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("B", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogBMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("B", positive: false, ct);
    }

    // ── C axis (rotary) ─────────────────────────────────

    [RelayCommand]
    private async Task JogCPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("C", positive: true, ct);
    }

    [RelayCommand]
    private async Task JogCMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("C", positive: false, ct);
    }

    // ── Release / Cancel ────────────────────────────────

    /// <summary>
    /// Releasing a jog button or key. Every held axis is dropped — letting go must always
    /// stop the machine. Only a continuous jog needs the stop command: a fixed step already
    /// moved on press, and cancelling it here would cut that step short.
    /// </summary>
    [RelayCommand]
    private async Task JogStopAsync(CancellationToken ct)
    {
        // Nothing of ours is down: never cancel a move this panel did not start.
        if (_heldAxes.Count == 0)
            return;

        bool stopContinuous = IsJogging && IsContinuous;

        _heldAxes.Clear();
        IsJogging = false;
        JogAxis = string.Empty;

        if (stopContinuous)
            await _grbl.SendRealTimeCommandAsync(GrblConstants.CMD_JOG_CANCEL, ct);
    }

    /// <summary>Cancel button — stops jogging whatever is held, and also clears a stuck axis.</summary>
    [RelayCommand]
    private async Task JogCancelAsync(CancellationToken ct)
    {
        _heldAxes.Clear();
        IsJogging = false;
        JogAxis = string.Empty;

        await _grbl.SendRealTimeCommandAsync(GrblConstants.CMD_JOG_CANCEL, ct);
    }

    // ── Internal ────────────────────────────────────────

    /// <summary>
    /// Press of a jog button or key. A held key repeats at the OS rate, and holding must not
    /// turn into repeated jogs, so the axis is remembered until it is released. A step that could
    /// not move anything (an unusable custom value) sends nothing at all.
    /// </summary>
    private async Task PressJogAsync(string axis, bool positive, CancellationToken ct)
    {
        if (!IsStepUsable)
            return;

        if (!_heldAxes.Add(positive ? $"{axis}+" : $"{axis}-"))
            return;

        await SendJogAsync(axis, positive, ct);
    }

    /// <summary>
    /// Build and send a $J= GCode jog command.
    /// Format: $J=G91 X10.000 F1000 (step) or $J=G91 X1000 F1000 (continuous)
    /// </summary>
    private async Task SendJogAsync(string axis, bool positive, CancellationToken ct)
    {
        string sign = positive ? "" : "-";
        string distance = IsContinuous
            ? ContinuousJogDistance.ToInvariantString("F0")
            : CurrentStepDistance.ToInvariantString("F3");

        JogAxis = axis;
        IsJogging = true;

        try
        {
            // No cancellation token: the command's token is cancelled when the button is pressed
            // again (or released), and a jog line that is on its way out must not be dropped
            // because of that. The release stops a continuous jog with a real-time jog cancel,
            // which is where stopping belongs. Commands also share the link one at a time
            // (ICommandArbiter), so the send can legitimately wait a moment behind another
            // conversation - and losing the move while it waits is exactly the bug this avoids.
            // Invariant: a GCode line never follows the machine operator's number format.
            await _grbl.SendLineAsync(
                $"$J=G91 {axis}{sign}{distance} F{JogFeedRate.ToInvariantString("F0")}",
                CancellationToken.None);
        }
        finally
        {
            // A continuous jog is still running: its end is the release, not the send.
            if (!IsContinuous)
            {
                IsJogging = false;
                JogAxis = string.Empty;
            }
        }
    }
}
