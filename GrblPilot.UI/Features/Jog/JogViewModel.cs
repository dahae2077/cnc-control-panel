/*
 * JogViewModel.cs - part of ioSender UI library
 *
 * Jog control ViewModel for manual axis movement.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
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
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Jog;

/// <summary>
/// Jog control — step distance selection, feed rate, per-axis jog commands.
/// Sends <see cref="JogCommand"/>s through <see cref="IControllerProtocol"/>; how a jog reaches the
/// controller (Grbl's <c>$J=</c> line, or a custom frame) is the protocol's business.
/// <para>
/// Jogging is a press/release pair, not a click: holding <c>X+</c> in continuous mode keeps
/// the machine moving and releasing stops it, while a fixed step moves once per press no
/// matter how long the button (or key) is held. The stop of a continuous jog is a real-time
/// jog cancel, so it does not wait behind the planner queue.
/// </para>
/// </summary>
public partial class JogViewModel : ObservableObject
{
    private readonly IControllerProtocol _controller;

    /// <summary>
    /// The machine's axis list, which decides whether the rotary pairs exist at all. It is the
    /// status ViewModel's because it describes the machine, not this panel.
    /// </summary>
    private readonly StatusViewModel _status;

    /// <summary>Predefined jog step distances in mm, in the order the step selector shows them.</summary>
    public static readonly double[] JogSteps = [0.001, 0.01, 0.1, 1.0, 10.0];

    /// <summary>Predefined jog feed rates in mm/min for the 5-column segmented selector (4 presets + custom).</summary>
    public static readonly double[] JogFeedPresets = [100.0, 500.0, 1000.0, 2000.0];

    /// <summary>Feed selector index representing the custom feed rate textbox.</summary>
    public static readonly int CustomFeedIndex = JogFeedPresets.Length;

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
    /// Incremented whenever a continuous jog starts or is stopped/cancelled, so a stop arriving
    /// while <see cref="IControllerProtocol.JogAsync"/> is still awaiting the arbiter still cancels
    /// the jog once it actually leaves the wire.
    /// </summary>
    private int _continuousJogGeneration;

    /// <summary>Distance under which the center press does not send a jog, in mm.</summary>
    private const double CenterTolerance = 0.0005;

    /// <summary>
    /// The only constructor. <paramref name="controller"/> is the protocol service — the ViewModel
    /// never opens a stream itself, so tests can substitute the protocol.
    /// <paramref name="status"/> owns the machine's axis list, which decides which rotary pairs the
    /// panel lays out.
    /// </summary>
    public JogViewModel(IControllerProtocol controller, StatusViewModel status)
    {
        _controller = controller;
        _status = status;

        // Which axes a machine has belongs to the machine, not to this panel: StatusViewModel reads
        // it out of the handshake. Re-publish its changes so the A/B/C rows follow (AxisAVisible).
        status.PropertyChanged += (_, e) =>
        {
            switch (e.PropertyName)
            {
                case nameof(StatusViewModel.ReportedAxes):
                    OnPropertyChanged(nameof(AxisAVisible));
                    OnPropertyChanged(nameof(AxisBVisible));
                    OnPropertyChanged(nameof(AxisCVisible));
                    OnPropertyChanged(nameof(HasRotaryAxes));
                    if (!HasRotaryAxes && IsRotaryJogTab)
                        IsRotaryJogTab = false;
                    break;
                case nameof(StatusViewModel.IsControllerConnected):
                    // The center press moves the machine, so it reads dead while no link can carry it.
                    OnPropertyChanged(nameof(IsCenterUsable));
                    break;
            }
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
    [NotifyPropertyChangedFor(nameof(IsStep001))]
    [NotifyPropertyChangedFor(nameof(IsStep01))]
    [NotifyPropertyChangedFor(nameof(IsStep1))]
    [NotifyPropertyChangedFor(nameof(IsStep10))]
    private int _jogStepIndex = 1;

    /// <summary>True when the tabbed unified jog pad is showing rotary axes (A/B/C).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLinearJogTab))]
    private bool _isRotaryJogTab;

    /// <summary>True when the tabbed unified jog pad is showing linear axes (X/Y/Z).</summary>
    public bool IsLinearJogTab => !IsRotaryJogTab;

    /// <summary>True when the segmented step selector has 0.01 mm active (index 2).</summary>
    public bool IsStep001 => JogStepIndex == 2;

    /// <summary>True when the segmented step selector has 0.1 mm active (index 3).</summary>
    public bool IsStep01 => JogStepIndex == 3;

    /// <summary>True when the segmented step selector has 1.0 mm active (index 4).</summary>
    public bool IsStep1 => JogStepIndex == 4;

    /// <summary>True when the segmented step selector has 10.0 mm active (index 5).</summary>
    public bool IsStep10 => JogStepIndex == 5;

    /// <summary>Selects the linear XYZ jog tab in the tabbed unified widget.</summary>
    [RelayCommand]
    private void ShowLinearJogTab() => IsRotaryJogTab = false;

    /// <summary>Selects the rotary ABC jog tab in the tabbed unified widget.</summary>
    [RelayCommand]
    private void ShowRotaryJogTab()
    {
        if (HasRotaryAxes)
            IsRotaryJogTab = true;
    }

    /// <summary>Selects a jog step preset by selector index (0=continuous, 1..5=presets, 6=custom).</summary>
    [RelayCommand]
    private void SetStepIndex(string? indexText)
    {
        if (int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)
            && idx >= ContinuousIndex
            && idx <= CustomStepIndex)
        {
            JogStepIndex = idx;
        }
    }

    /// <summary>
    /// The step the operator typed for <see cref="CustomStepIndex"/>, held as text: a half-typed
    /// number ("0.") belongs in the box, and a step that cannot be used has to be visible as such
    /// rather than silently falling back to an old value. See <see cref="CustomStep"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomStep))]
    [NotifyPropertyChangedFor(nameof(CurrentStepDistance))]
    [NotifyPropertyChangedFor(nameof(IsStepUsable))]
    private string _customStepText = "0.5";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStepUsable))]
    private double _jogFeedRate = 1000.0;

    /// <summary>
    /// Index into the feed preset selector: 0..3 for <see cref="JogFeedPresets"/>,
    /// or <see cref="CustomFeedIndex"/> for <see cref="CustomFeedText"/>.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFeed100))]
    [NotifyPropertyChangedFor(nameof(IsFeed500))]
    [NotifyPropertyChangedFor(nameof(IsFeed1000))]
    [NotifyPropertyChangedFor(nameof(IsFeed2000))]
    [NotifyPropertyChangedFor(nameof(IsCustomFeed))]
    private int _jogFeedIndex = 2;

    /// <summary>Custom feed rate text in mm/min when <see cref="IsCustomFeed"/> is active.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomFeed))]
    private string _customFeedText = "1500";

    partial void OnJogFeedIndexChanged(int value)
    {
        if (value == CustomFeedIndex)
            JogFeedRate = CustomFeed;
        else if (value >= 0 && value < JogFeedPresets.Length)
            JogFeedRate = JogFeedPresets[value];
    }

    partial void OnCustomFeedTextChanged(string value)
    {
        if (IsCustomFeed)
            JogFeedRate = CustomFeed;
    }

    public bool IsFeed100 => JogFeedIndex == 0;
    public bool IsFeed500 => JogFeedIndex == 1;
    public bool IsFeed1000 => JogFeedIndex == 2;
    public bool IsFeed2000 => JogFeedIndex == 3;
    public bool IsCustomFeed => JogFeedIndex == CustomFeedIndex;

    public double CustomFeed =>
        double.TryParse(CustomFeedText, NumberStyles.Float, CultureInfo.CurrentCulture, out double feed) && feed > 0
            ? feed
            : 0.0;

    /// <summary>Selects a jog feed preset by index (0..3=presets, 4=custom).</summary>
    [RelayCommand]
    private void SetFeedIndex(string? indexText)
    {
        if (!int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx)
            || idx < 0
            || idx > CustomFeedIndex)
            return;

        JogFeedIndex = idx;
        JogFeedRate = idx == CustomFeedIndex ? CustomFeed : JogFeedPresets[idx];
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCenterUsable))]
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
    /// False while the selected step or feed rate cannot move the machine — an empty or non-positive
    /// custom value, or a non-positive feed rate. The jog buttons are disabled with it, so nothing
    /// is sent that would do nothing or be rejected by the controller.
    /// </summary>
    public bool IsStepUsable => JogFeedRate > 0 && (IsContinuous || CurrentStepDistance > 0);

    /// <summary>
    /// Whether the center press can move the machine: a link is open and no jog is already running.
    /// The center move is a real move, so it must not look alive while nothing can carry it.
    /// </summary>
    public bool IsCenterUsable => _status.IsControllerConnected && !IsJogging;

    /// <summary>
    /// Applies the application settings' jog defaults. The settings screen indexes its five presets
    /// from zero (0.001 … 10.0); this panel indexes the selector from one, with continuous first, so
    /// the preset is shifted by one. A negative or out-of-range index clamps to a usable step.
    /// </summary>
    /// <summary>
    /// Applies the startup defaults from app configuration. The dialog lists the five preset steps
    /// starting at zero (with <c>JogSteps.Length</c> meaning custom), while this panel puts
    /// <see cref="ContinuousIndex"/> at zero, so every preset is shifted by one.
    /// </summary>
    public void ApplyDefaults(
        int defaultStepIndex,
        double feedRate,
        bool stepMode,
        string? customStepText = null,
        string? customFeedText = null,
        int? defaultFeedIndex = null)
    {
        if (!string.IsNullOrWhiteSpace(customFeedText))
            CustomFeedText = customFeedText;

        if (defaultFeedIndex is int fIdx && fIdx >= 0 && fIdx <= CustomFeedIndex)
        {
            JogFeedIndex = fIdx;
            JogFeedRate = fIdx == CustomFeedIndex ? CustomFeed : JogFeedPresets[fIdx];
        }
        else if (feedRate > 0)
        {
            JogFeedRate = feedRate;
        }

        if (!string.IsNullOrWhiteSpace(customStepText))
            CustomStepText = customStepText;

        JogStepIndex = !stepMode
            ? ContinuousIndex
            : defaultStepIndex == JogSteps.Length
                ? CustomStepIndex
                : Math.Clamp(defaultStepIndex, 0, JogSteps.Length - 1) + 1;
    }

    // ── Probing dialog ──────────────────────────────────

    /// <summary>
    /// Opens the probing dialog. The shell assigns it (<see cref="GrblPilot.UI.Shell.MainViewModel"/>):
    /// the dialog belongs to the probing feature and the button belongs to this panel, so the shell is
    /// what joins the two — the same place every other feature-to-feature request is joined. Null
    /// (a panel hosted on its own) makes the button a no-op rather than a broken binding.
    /// </summary>
    public Action? ProbingRequested { get; set; }

    /// <summary>The jog panel's probing button — one modal action beside the jog keys.</summary>
    [RelayCommand]
    private void OpenProbing() => ProbingRequested?.Invoke();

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

    /// <summary>True when the controller reports at least one rotary axis (A, B, or C).</summary>
    public bool HasRotaryAxes => AxisAVisible || AxisBVisible || AxisCVisible;

    // ── X axis ──────────────────────────────────────────

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogXPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("X", positive: true, ct);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogXMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("X", positive: false, ct);
    }

    // ── Y axis ──────────────────────────────────────────

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogYPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("Y", positive: true, ct);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogYMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("Y", positive: false, ct);
    }

    // ── Z axis ──────────────────────────────────────────

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogZPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("Z", positive: true, ct);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogZMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("Z", positive: false, ct);
    }

    // ── A axis (rotary) ─────────────────────────────────

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogAPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("A", positive: true, ct);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogAMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("A", positive: false, ct);
    }

    // ── B axis (rotary) ─────────────────────────────────

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogBPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("B", positive: true, ct);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogBMinusAsync(CancellationToken ct)
    {
        await PressJogAsync("B", positive: false, ct);
    }

    // ── C axis (rotary) ─────────────────────────────────

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogCPlusAsync(CancellationToken ct)
    {
        await PressJogAsync("C", positive: true, ct);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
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
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogStopAsync(CancellationToken ct)
    {
        // Nothing of ours is down: never cancel a move this panel did not start.
        if (_heldAxes.Count == 0)
            return;

        bool stopContinuous = IsJogging && IsContinuous;

        _continuousJogGeneration++;
        _heldAxes.Clear();
        IsJogging = false;
        JogAxis = string.Empty;

        if (stopContinuous)
            await _controller.JogCancelAsync(ct);
    }

    /// <summary>Cancel button — stops jogging whatever is held, and also clears a stuck axis.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task JogCancelAsync(CancellationToken ct)
    {
        _continuousJogGeneration++;
        _heldAxes.Clear();
        IsJogging = false;
        JogAxis = string.Empty;

        await _controller.JogCancelAsync(ct);
    }

    /// <summary>
    /// Move X and Y back to the work origin — the operator's "center". The move is two ordinary jog
    /// commands, not a <c>G0</c>: the controller's jog handling, the sender's one-command-at-a-time
    /// rule and the feed rate in the panel stay in force. A <c>G0</c> here would bypass all three.
    /// </summary>
    /// <remarks>
    /// The distance is the work position the DRO shows, so the button returns to the origin the
    /// operator zeroed. Z is left alone: moving it down to zero would plunge the tool into the work.
    /// </remarks>
    [RelayCommand]
    private async Task JogCenterAsync(CancellationToken ct)
    {
        if (!IsCenterUsable)
            return;

        double x = _status.PosX;
        double y = _status.PosY;

        if (Math.Abs(x) < CenterTolerance && Math.Abs(y) < CenterTolerance)
            return;

        IsJogging = true;
        JogAxis = "XY";

        try
        {
            if (Math.Abs(x) >= CenterTolerance)
                await _controller.JogAsync(new JogCommand('X', -x, JogFeedRate), ct);

            if (Math.Abs(y) >= CenterTolerance)
                await _controller.JogAsync(new JogCommand('Y', -y, JogFeedRate), ct);
        }
        finally
        {
            IsJogging = false;
            JogAxis = string.Empty;
        }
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

        string key = positive ? $"{axis}+" : $"{axis}-";
        if (!_heldAxes.Add(key))
            return;

        await SendJogAsync(axis, positive, key, ct);
    }

    /// <summary>
    /// Build and send a jog move. A fixed step travels <see cref="CurrentStepDistance"/>; a
    /// continuous one travels further than any axis so it only ends on the release.
    /// </summary>
    private async Task SendJogAsync(string axis, bool positive, string key, CancellationToken ct)
    {
        bool continuous = IsContinuous;
        double distance = continuous ? ContinuousJogDistance : CurrentStepDistance;
        var command = new JogCommand(axis[0], positive ? distance : -distance, JogFeedRate);
        int generation = continuous ? ++_continuousJogGeneration : _continuousJogGeneration;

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
            await _controller.JogAsync(command, CancellationToken.None);

            // If the operator released (or cancelled) while this continuous jog was waiting for
            // the arbiter, cancel it right now so it cannot keep moving after release.
            if (continuous && generation != _continuousJogGeneration)
            {
                await _controller.JogCancelAsync(CancellationToken.None);
            }
        }
        catch
        {
            // Never leave an axis stuck in _heldAxes after a failed send.
            _heldAxes.Remove(key);
            throw;
        }
        finally
        {
            // A step jog is finished as soon as it is sent, but keep its held slot until release
            // so a held key repeating at the OS rate still moves only once per press. A continuous
            // jog stays active until released or cancelled.
            if (!continuous || generation != _continuousJogGeneration)
            {
                IsJogging = false;
                JogAxis = string.Empty;
            }
        }
    }
}
