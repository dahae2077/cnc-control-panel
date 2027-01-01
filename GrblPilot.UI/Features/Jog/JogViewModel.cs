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

    /// <summary>Unified machine operation state used to gate jogging and probing.</summary>
    private readonly IMachineOperationState? _operationState;

    /// <summary>Predefined jog step distances in mm, in the order the step selector shows them.</summary>
    public static readonly double[] JogSteps = [0.001, 0.01, 0.1, 1.0, 10.0];

    /// <summary>Normalized token stored for a continuous jog step slot.</summary>
    public const string ContinuousSlotToken = "continuous";

    /// <summary>Default values for the 4 configurable quick-step buttons on the jog strip.</summary>
    public static readonly string[] DefaultStepSlots = [ContinuousSlotToken, "0.01", "0.1", "1"];

    /// <summary>Default value for the 5th (custom) quick-step button.</summary>
    public const string DefaultCustomStepValue = "0.001";

    /// <summary>Slot index of the 5th (custom) button on the 5-button jog strip.</summary>
    public const int CustomSlotIndex = 4;

    /// <summary>Number of configurable preset buttons before the custom button.</summary>
    public const int ConfigurableSlotCount = 4;

    /// <summary>Predefined jog feed rates in mm/min for the 5-column segmented selector (4 presets + custom).</summary>
    public static readonly double[] JogFeedPresets = [100.0, 500.0, 1000.0, 2000.0];

    /// <summary>Default values for the 4 configurable quick-feed buttons on the jog strip.</summary>
    public static readonly string[] DefaultFeedSlots = ["100", "500", "1000", "2000"];

    /// <summary>Default value for the 5th (custom) quick-feed button.</summary>
    public const string DefaultCustomFeedValue = "1500";

    /// <summary>Slot index of the 5th (custom) feed button on the 5-button jog strip.</summary>
    public const int CustomFeedSlotIndex = 4;

    /// <summary>Feed selector index representing the custom feed rate textbox.</summary>
    public static readonly int CustomFeedIndex = JogFeedPresets.Length;

    /// <summary>
    /// Step selector index that means "move while held". The selector lists it first, so the
    /// index is the item order declared by <c>JogView.xaml</c> — see <see cref="JogStepIndex"/>.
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
    public JogViewModel(IControllerProtocol controller, StatusViewModel status,
                        IMachineOperationState? operationState = null)
    {
        _controller = controller;
        _status = status;
        _operationState = operationState;

        if (_operationState is not null)
        {
            _operationState.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(IMachineOperationState.CanJog)
                    or nameof(IMachineOperationState.CanProbe)
                    or nameof(IMachineOperationState.Current))
                {
                    OnPropertyChanged(nameof(IsJogAllowed));
                    OnPropertyChanged(nameof(IsStepUsable));
                    OnPropertyChanged(nameof(IsCenterUsable));
                    OnPropertyChanged(nameof(CanOpenProbing));
                    JogCenterCommand.NotifyCanExecuteChanged();
                    OpenProbingCommand.NotifyCanExecuteChanged();
                }
            };
        }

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
                case nameof(StatusViewModel.MaxFeedRate):
                    OnPropertyChanged(nameof(FeedSliderMaxValue));
                    OnPropertyChanged(nameof(FeedSliderCustomStopValue));
                    OnPropertyChanged(nameof(FeedSliderMidLabelText));
                    OnPropertyChanged(nameof(FeedSliderMaxLabelText));
                    OnPropertyChanged(nameof(FeedSliderMidPosition));
                    OnPropertyChanged(nameof(FeedSliderMaxPosition));
                    OnPropertyChanged(nameof(JogFeedSliderValue));
                    break;
                case nameof(StatusViewModel.IsInchMode):
                    OnPropertyChanged(nameof(StepUnitText));
                    break;
            }
        };
    }

    // ── Jog parameters ──────────────────────────────────

    private readonly string[] _stepSlotValues = [.. DefaultStepSlots];
    private bool _useSlotOverride;
    private bool _slotOverrideIsContinuous;
    private double _slotOverrideDistance;
    private bool _syncingSlotFromIndex;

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
    [NotifyPropertyChangedFor(nameof(JogStepSliderIndex))]
    [NotifyPropertyChangedFor(nameof(StepDisplayText))]
    private int _jogStepIndex = 1;

    partial void OnJogStepIndexChanged(int value)
    {
        if (_syncingSlotFromIndex)
            return;

        _useSlotOverride = false;
        ActiveStepSlotIndex = FindMatchingSlotIndex(value);
    }

    /// <summary>Active button index on the 5-button jog strip (0..3 configurable slots, 4 custom, -1 none).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStepSlot1Selected))]
    [NotifyPropertyChangedFor(nameof(IsStepSlot2Selected))]
    [NotifyPropertyChangedFor(nameof(IsStepSlot3Selected))]
    [NotifyPropertyChangedFor(nameof(IsStepSlot4Selected))]
    [NotifyPropertyChangedFor(nameof(IsStepSlotCustomSelected))]
    private int _activeStepSlotIndex = -1;

    /// <summary>True when the 5th (custom) jog strip button is currently in inline edit mode.</summary>
    [ObservableProperty]
    private bool _isEditingCustomStep;

    /// <summary>Draft text while editing the 5th (custom) jog strip button inline.</summary>
    [ObservableProperty]
    private string _editingCustomStepText = DefaultCustomStepValue;

    /// <summary>
    /// Invoked when inline editing of the custom jog step commits a valid value, so the shell can
    /// persist it back to application configuration without coupling the two ViewModels.
    /// </summary>
    public Action<string>? CustomStepCommitted { get; set; }

    public string StepSlot1Text => FormatSlotText(0);
    public string StepSlot2Text => FormatSlotText(1);
    public string StepSlot3Text => FormatSlotText(2);
    public string StepSlot4Text => FormatSlotText(3);

    public bool IsStepSlot1Continuous => IsContinuousSlotToken(_stepSlotValues[0]);
    public bool IsStepSlot2Continuous => IsContinuousSlotToken(_stepSlotValues[1]);
    public bool IsStepSlot3Continuous => IsContinuousSlotToken(_stepSlotValues[2]);
    public bool IsStepSlot4Continuous => IsContinuousSlotToken(_stepSlotValues[3]);

    public bool IsStepSlot1Selected => ActiveStepSlotIndex == 0;
    public bool IsStepSlot2Selected => ActiveStepSlotIndex == 1;
    public bool IsStepSlot3Selected => ActiveStepSlotIndex == 2;
    public bool IsStepSlot4Selected => ActiveStepSlotIndex == 3;
    public bool IsStepSlotCustomSelected => ActiveStepSlotIndex == CustomSlotIndex || (!_useSlotOverride && IsCustomStep);

    /// <summary>True when the tabbed unified jog pad is showing rotary axes (A/B/C).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLinearJogTab))]
    private bool _isRotaryJogTab;

    /// <summary>True when the tabbed unified jog pad is showing linear axes (X/Y/Z).</summary>
    public bool IsLinearJogTab => !IsRotaryJogTab;

    /// <summary>
    /// Discrete slider position (0..5) ordered from finest step to continuous:
    /// 0=0.001, 1=0.01, 2=0.1, 3=1, 4=10, 5=continuous.
    /// Custom values entered via the value readout snap the thumb to the nearest preset step.
    /// </summary>
    public int JogStepSliderIndex
    {
        get
        {
            if (IsContinuous)
                return JogSteps.Length;

            double distance = CurrentStepDistance;
            int nearest = 0;
            double bestDiff = double.MaxValue;
            for (int i = 0; i < JogSteps.Length; i++)
            {
                double diff = Math.Abs(JogSteps[i] - distance);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    nearest = i;
                }
            }

            return nearest;
        }
        set
        {
            if (IsEditingCustomStep)
                IsEditingCustomStep = false;

            int clamped = Math.Clamp(value, 0, JogSteps.Length);
            JogStepIndex = clamped == JogSteps.Length
                ? ContinuousIndex
                : clamped + 1;
        }
    }

    /// <summary>Display unit label for the current jog step distance ("mm" or "in").</summary>
    public string StepUnitText => _status.IsInchMode ? "in" : "mm";

    /// <summary>Formatted numeric step text for the current selection (empty when continuous).</summary>
    public string StepDisplayText =>
        IsContinuous ? string.Empty
        : IsCustomStep ? CustomStepText
        : CurrentStepDistance > 0 ? CurrentStepDistance.ToString("0.####", CultureInfo.InvariantCulture)
        : "0";

    /// <summary>Minimum selectable feed rate on the control panel slider (mm/min).</summary>
    public const double FeedSliderMin = 100.0;

    /// <summary>Maximum selectable feed rate on the control panel slider before the custom stop (mm/min).</summary>
    public const double FeedSliderMax = 3000.0;

    /// <summary>Step increment on the feed rate slider (mm/min).</summary>
    public const double FeedSliderStep = 100.0;

    /// <summary>Slider stop immediately after <see cref="FeedSliderMax"/> representing the custom feed rate.</summary>
    public const double FeedSliderCustomValue = FeedSliderMax + FeedSliderStep;

    /// <summary>
    /// Effective maximum feed rate on the slider (mm/min). Uses the controller's <c>$110</c>–<c>$112</c>
    /// maximum when known, falling back to <see cref="FeedSliderMax"/>.
    /// </summary>
    public double FeedSliderMaxValue =>
        _status.MaxFeedRate >= FeedSliderMin ? _status.MaxFeedRate : FeedSliderMax;

    /// <summary>Effective slider maximum including the trailing custom stop.</summary>
    public double FeedSliderCustomStopValue => FeedSliderMaxValue + FeedSliderStep;

    /// <summary>Compact tick label for the midpoint of the feed slider (e.g. "1.5k", "7.5k").</summary>
    public string FeedSliderMidLabelText => FormatCompactFeed((FeedSliderMin + FeedSliderMaxValue) * 0.5d);

    /// <summary>Compact tick label for the maximum direct feed rate (e.g. "3k", "15k").</summary>
    public string FeedSliderMaxLabelText => FormatCompactFeed(FeedSliderMaxValue);

    /// <summary>Normalized tick position (0..1) of the midpoint label along the slider track.</summary>
    public double FeedSliderMidPosition => 0.5d;

    /// <summary>Normalized tick position (0..1) of the maximum direct feed rate label along the slider track.</summary>
    public double FeedSliderMaxPosition => 1.0d;

    private static string FormatCompactFeed(double feed) =>
        feed >= 1000d ? $"{feed / 1000d:0.#}k" : $"{feed:0}";

    /// <summary>
    /// Feed slider value clamped to <see cref="FeedSliderMin"/>..<see cref="FeedSliderMaxValue"/>.
    /// Moving the slider never jumps to a separate custom value slot.
    /// </summary>
    public double JogFeedSliderValue
    {
        get => Math.Clamp(JogFeedRate, FeedSliderMin, FeedSliderMaxValue);
        set
        {
            if (IsEditingCustomFeed)
                IsEditingCustomFeed = false;

            double snapped = Math.Clamp(
                Math.Round(value / FeedSliderStep) * FeedSliderStep,
                FeedSliderMin,
                FeedSliderMaxValue);

            int presetIdx = FindFeedPresetIndex(snapped);
            _syncingFeedSlotFromIndex = true;
            try
            {
                JogFeedIndex = presetIdx;
                JogFeedRate = snapped;
                ActiveFeedSlotIndex = FindMatchingFeedSlotIndex(snapped);
            }
            finally
            {
                _syncingFeedSlotFromIndex = false;
            }

            OnPropertyChanged(nameof(JogFeedSliderValue));
            OnPropertyChanged(nameof(IsCustomFeed));
            OnPropertyChanged(nameof(IsFeedSlotCustomSelected));
            OnPropertyChanged(nameof(IsStepUsable));
        }
    }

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

    /// <summary>Selects one of the 5 quick-step buttons (0..3 configurable slots, 4 custom).</summary>
    [RelayCommand]
    private void SetStepSlot(string? indexText)
    {
        if (!int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int slotIndex)
            || slotIndex < 0
            || slotIndex > CustomSlotIndex)
        {
            return;
        }

        IsEditingCustomStep = false;
        ActivateStepSlot(slotIndex);
    }

    /// <summary>Switches the 5th (custom) jog strip button into inline edit mode.</summary>
    [RelayCommand]
    private void BeginEditCustomStep()
    {
        EditingCustomStepText = !IsContinuous && CurrentStepDistance > 0
            ? CurrentStepDistance.ToString("0.####", CultureInfo.InvariantCulture)
            : CustomStepText;
        IsEditingCustomStep = true;
    }

    /// <summary>
    /// Validates and commits the inline custom step text, updates configuration via
    /// <see cref="CustomStepCommitted"/>, exits edit mode, and activates the custom slot.
    /// </summary>
    [RelayCommand]
    private void CommitEditCustomStep()
    {
        if (!IsEditingCustomStep)
            return;

        string candidate = EditingCustomStepText?.Trim() ?? string.Empty;
        if (TryParsePositiveStep(candidate, out double parsed))
        {
            double maxTravel = _status.MaxTravelMm;
            if (maxTravel > 0d)
            {
                double maxAllowed = _status.IsInchMode ? maxTravel / 25.4d : maxTravel;
                if (parsed > maxAllowed)
                    parsed = maxAllowed;
            }

            for (int i = 0; i < JogSteps.Length; i++)
            {
                if (Math.Abs(JogSteps[i] - parsed) < 1e-6)
                {
                    IsEditingCustomStep = false;
                    JogStepIndex = i + 1;
                    return;
                }
            }

            string normalized = parsed.ToString("0.####", CultureInfo.InvariantCulture);
            CustomStepText = normalized;
            CustomStepCommitted?.Invoke(normalized);
        }

        IsEditingCustomStep = false;
        ActivateStepSlot(CustomSlotIndex);
    }

    /// <summary>Cancels inline custom step editing without modifying the current value.</summary>
    [RelayCommand]
    private void CancelEditCustomStep()
    {
        IsEditingCustomStep = false;
        EditingCustomStepText = CustomStepText;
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
    [NotifyPropertyChangedFor(nameof(JogStepSliderIndex))]
    [NotifyPropertyChangedFor(nameof(StepDisplayText))]
    private string _customStepText = DefaultCustomStepValue;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStepUsable))]
    [NotifyPropertyChangedFor(nameof(JogFeedSliderValue))]
    private double _jogFeedRate = 1000.0;

    private readonly string[] _feedSlotValues = [.. DefaultFeedSlots];
    private bool _syncingFeedSlotFromIndex;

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
    [NotifyPropertyChangedFor(nameof(IsFeedSlotCustomSelected))]
    [NotifyPropertyChangedFor(nameof(JogFeedSliderValue))]
    private int _jogFeedIndex = 2;

    /// <summary>Active button index on the 5-button feed strip (0..3 configurable slots, 4 custom, -1 none).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFeedSlot1Selected))]
    [NotifyPropertyChangedFor(nameof(IsFeedSlot2Selected))]
    [NotifyPropertyChangedFor(nameof(IsFeedSlot3Selected))]
    [NotifyPropertyChangedFor(nameof(IsFeedSlot4Selected))]
    [NotifyPropertyChangedFor(nameof(IsFeedSlotCustomSelected))]
    private int _activeFeedSlotIndex = 2;

    /// <summary>True when the 5th (custom) feed strip button is currently in inline edit mode.</summary>
    [ObservableProperty]
    private bool _isEditingCustomFeed;

    /// <summary>Draft text while editing the 5th (custom) feed strip button inline.</summary>
    [ObservableProperty]
    private string _editingCustomFeedText = DefaultCustomFeedValue;

    /// <summary>
    /// Invoked when inline editing of the custom feed rate commits a valid value, so the shell can
    /// persist it back to application configuration without coupling the two ViewModels.
    /// </summary>
    public Action<string>? CustomFeedCommitted { get; set; }

    public string FeedSlot1Text => _feedSlotValues[0];
    public string FeedSlot2Text => _feedSlotValues[1];
    public string FeedSlot3Text => _feedSlotValues[2];
    public string FeedSlot4Text => _feedSlotValues[3];

    public bool IsFeedSlot1Selected => ActiveFeedSlotIndex == 0;
    public bool IsFeedSlot2Selected => ActiveFeedSlotIndex == 1;
    public bool IsFeedSlot3Selected => ActiveFeedSlotIndex == 2;
    public bool IsFeedSlot4Selected => ActiveFeedSlotIndex == 3;
    public bool IsFeedSlotCustomSelected => ActiveFeedSlotIndex == CustomFeedSlotIndex || IsCustomFeed;

    /// <summary>Custom feed rate text in mm/min when <see cref="IsCustomFeed"/> is active.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CustomFeed))]
    private string _customFeedText = DefaultCustomFeedValue;

    partial void OnJogFeedIndexChanged(int value)
    {
        if (value == CustomFeedIndex)
            JogFeedRate = CustomFeed;
        else if (value >= 0 && value < JogFeedPresets.Length)
            JogFeedRate = JogFeedPresets[value];

        if (!_syncingFeedSlotFromIndex)
            ActiveFeedSlotIndex = value == CustomFeedIndex ? CustomFeedSlotIndex : FindMatchingFeedSlotIndex(JogFeedRate);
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
        TryParsePositiveStep(CustomFeedText, out double feed) ? feed : 0.0;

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

    /// <summary>Selects one of the 5 quick-feed buttons (0..3 configurable slots, 4 custom).</summary>
    [RelayCommand]
    private void SetFeedSlot(string? indexText)
    {
        if (!int.TryParse(indexText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int slotIndex)
            || slotIndex < 0
            || slotIndex > CustomFeedSlotIndex)
        {
            return;
        }

        IsEditingCustomFeed = false;
        ActivateFeedSlot(slotIndex);
    }

    /// <summary>Switches the 5th (custom) feed strip button into inline edit mode.</summary>
    [RelayCommand]
    private void BeginEditCustomFeed()
    {
        EditingCustomFeedText = JogFeedRate > 0
            ? JogFeedRate.ToString("0.####", CultureInfo.InvariantCulture)
            : CustomFeedText;
        IsEditingCustomFeed = true;
    }

    /// <summary>
    /// Validates and commits the inline custom feed text, updates configuration via
    /// <see cref="CustomFeedCommitted"/>, exits edit mode, and activates the custom feed slot.
    /// </summary>
    [RelayCommand]
    private void CommitEditCustomFeed()
    {
        if (!IsEditingCustomFeed)
            return;

        string candidate = EditingCustomFeedText?.Trim() ?? string.Empty;
        if (TryParsePositiveStep(candidate, out double parsed))
        {
            // Clamp to the slider/controller feed rate range (same validation policy as spindle RPM).
            double clamped = Math.Clamp(parsed, FeedSliderMin, FeedSliderMaxValue);
            string normalized = clamped.ToString("0.####", CultureInfo.InvariantCulture);

            int presetIdx = FindFeedPresetIndex(clamped);
            _syncingFeedSlotFromIndex = true;
            try
            {
                CustomFeedText = normalized;
                JogFeedIndex = presetIdx;
                JogFeedRate = clamped;
                ActiveFeedSlotIndex = FindMatchingFeedSlotIndex(clamped);
            }
            finally
            {
                _syncingFeedSlotFromIndex = false;
            }

            CustomFeedCommitted?.Invoke(normalized);
            IsEditingCustomFeed = false;
            OnPropertyChanged(nameof(JogFeedSliderValue));
            OnPropertyChanged(nameof(IsCustomFeed));
            OnPropertyChanged(nameof(IsFeedSlotCustomSelected));
            OnPropertyChanged(nameof(IsStepUsable));
            return;
        }

        IsEditingCustomFeed = false;
        OnPropertyChanged(nameof(JogFeedSliderValue));
    }

    /// <summary>Cancels inline custom feed editing without modifying the current value.</summary>
    [RelayCommand]
    private void CancelEditCustomFeed()
    {
        IsEditingCustomFeed = false;
        EditingCustomFeedText = CustomFeedText;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCenterUsable))]
    private bool _isJogging;

    partial void OnIsJoggingChanged(bool value)
    {
        _operationState?.SetJogging(value);
    }

    [ObservableProperty]
    private string _jogAxis = string.Empty;

    /// <summary>Current step distance in mm, or 0 for continuous.</summary>
    public double CurrentStepDistance =>
        _useSlotOverride
            ? (_slotOverrideIsContinuous ? 0.0 : _slotOverrideDistance)
            : IsContinuous ? 0.0
            : IsCustomStep ? CustomStep
            : JogStepIndex >= 1 && JogStepIndex <= JogSteps.Length ? JogSteps[JogStepIndex - 1]
            : 0.0;

    /// <summary>True when continuous jog mode is selected.</summary>
    public bool IsContinuous =>
        _useSlotOverride ? _slotOverrideIsContinuous : JogStepIndex == ContinuousIndex;

    /// <summary>True when the step is the one the operator typed.</summary>
    public bool IsCustomStep => !_useSlotOverride && JogStepIndex == CustomStepIndex;

    /// <summary>
    /// The typed step in mm, or 0 while the box does not hold a number the machine can move by.
    /// A step has to be positive: which way to go is the button's job, not the sign's.
    /// </summary>
    public double CustomStep =>
        TryParsePositiveStep(CustomStepText, out double mm) ? mm : 0.0;

    /// <summary>True when jogging is permitted by the unified operation state.</summary>
    public bool IsJogAllowed => _operationState?.CanJog ?? true;

    /// <summary>True when opening the probing dialog is permitted by the unified operation state.</summary>
    public bool CanOpenProbing => _operationState?.CanProbe ?? true;

    /// <summary>
    /// False while the selected step or feed rate cannot move the machine — an empty or non-positive
    /// custom value, or a non-positive feed rate — or while the unified operation state forbids jogging.
    /// The jog buttons are disabled with it, so nothing is sent that would do nothing or be rejected by the controller.
    /// </summary>
    public bool IsStepUsable => IsJogAllowed && JogFeedRate > 0 && (IsContinuous || CurrentStepDistance > 0);

    /// <summary>
    /// Whether the center press can move the machine: a link is open, jogging is allowed, and no jog is already running.
    /// The center move is a real move, so it must not look alive while nothing can carry it.
    /// </summary>
    public bool IsCenterUsable => _status.IsControllerConnected && IsJogAllowed && !IsJogging;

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
        int? defaultFeedIndex = null,
        IReadOnlyList<string>? stepSlots = null,
        IReadOnlyList<string>? feedSlots = null)
    {
        if (stepSlots is not null)
            ApplyStepSlots(stepSlots);

        if (feedSlots is not null)
            ApplyFeedSlots(feedSlots);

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

        ActiveStepSlotIndex = FindMatchingSlotIndex(JogStepIndex);
        ActiveFeedSlotIndex = JogFeedIndex == CustomFeedIndex
            ? CustomFeedSlotIndex
            : FindMatchingFeedSlotIndex(JogFeedRate);
    }

    /// <summary>Updates the 4 configurable quick-feed button values without disturbing the active feed mode.</summary>
    public void ApplyFeedSlots(IReadOnlyList<string> feedSlots)
    {
        for (int i = 0; i < ConfigurableSlotCount; i++)
        {
            string raw = i < feedSlots.Count ? feedSlots[i] : DefaultFeedSlots[i];
            _feedSlotValues[i] = TryParsePositiveStep(raw, out double f)
                ? f.ToString("0.####", CultureInfo.InvariantCulture)
                : DefaultFeedSlots[i];
        }

        OnPropertyChanged(nameof(FeedSlot1Text));
        OnPropertyChanged(nameof(FeedSlot2Text));
        OnPropertyChanged(nameof(FeedSlot3Text));
        OnPropertyChanged(nameof(FeedSlot4Text));

        if (ActiveFeedSlotIndex >= 0 && ActiveFeedSlotIndex < ConfigurableSlotCount)
        {
            ActivateFeedSlot(ActiveFeedSlotIndex);
        }
        else if (!IsCustomFeed)
        {
            ActiveFeedSlotIndex = FindMatchingFeedSlotIndex(JogFeedRate);
        }
    }

    private void ActivateFeedSlot(int slotIndex)
    {
        ActiveFeedSlotIndex = slotIndex;
        _syncingFeedSlotFromIndex = true;
        try
        {
            if (slotIndex == CustomFeedSlotIndex)
            {
                JogFeedIndex = CustomFeedIndex;
                JogFeedRate = CustomFeed;
            }
            else if (TryParsePositiveStep(_feedSlotValues[slotIndex], out double feed))
            {
                int presetIdx = FindFeedPresetIndex(feed);
                if (presetIdx >= 0)
                    JogFeedIndex = presetIdx;

                JogFeedRate = feed;
            }
        }
        finally
        {
            _syncingFeedSlotFromIndex = false;
        }

        OnPropertyChanged(nameof(IsStepUsable));
        OnPropertyChanged(nameof(IsFeedSlotCustomSelected));
    }

    private int FindMatchingFeedSlotIndex(double feedRate)
    {
        for (int i = 0; i < ConfigurableSlotCount; i++)
        {
            if (TryParsePositiveStep(_feedSlotValues[i], out double slotFeed)
                && Math.Abs(slotFeed - feedRate) < 0.001)
            {
                return i;
            }
        }
        return -1;
    }

    private static int FindFeedPresetIndex(double feedRate)
    {
        for (int i = 0; i < JogFeedPresets.Length; i++)
        {
            if (Math.Abs(JogFeedPresets[i] - feedRate) < 0.001)
                return i;
        }
        return -1;
    }

    /// <summary>Updates the 4 configurable quick-step button values without disturbing the active step mode.</summary>
    public void ApplyStepSlots(IReadOnlyList<string> stepSlots)
    {
        for (int i = 0; i < ConfigurableSlotCount; i++)
        {
            string raw = i < stepSlots.Count ? stepSlots[i] : DefaultStepSlots[i];
            _stepSlotValues[i] = NormalizeSlotValue(raw, DefaultStepSlots[i]);
        }

        OnPropertyChanged(nameof(StepSlot1Text));
        OnPropertyChanged(nameof(StepSlot2Text));
        OnPropertyChanged(nameof(StepSlot3Text));
        OnPropertyChanged(nameof(StepSlot4Text));
        OnPropertyChanged(nameof(IsStepSlot1Continuous));
        OnPropertyChanged(nameof(IsStepSlot2Continuous));
        OnPropertyChanged(nameof(IsStepSlot3Continuous));
        OnPropertyChanged(nameof(IsStepSlot4Continuous));

        if (ActiveStepSlotIndex >= 0 && ActiveStepSlotIndex < ConfigurableSlotCount)
        {
            ActivateStepSlot(ActiveStepSlotIndex);
        }
        else if (!_useSlotOverride)
        {
            ActiveStepSlotIndex = FindMatchingSlotIndex(JogStepIndex);
        }
    }

    /// <summary>Returns true when a configured slot token represents continuous jogging.</summary>
    public static bool IsContinuousSlotToken(string? value)
    {
        string trimmed = value?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
            return true;

        return trimmed.Equals(ContinuousSlotToken, StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("연속", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("cont", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("cont.", StringComparison.OrdinalIgnoreCase)
            || (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d == 0.0);
    }

    /// <summary>Normalizes a configured step slot value into either <see cref="ContinuousSlotToken"/> or a positive number string.</summary>
    public static string NormalizeSlotValue(string? value, string fallback)
    {
        if (IsContinuousSlotToken(value))
            return ContinuousSlotToken;

        if (TryParsePositiveStep(value, out double mm))
            return mm.ToString("0.####", CultureInfo.InvariantCulture);

        return IsContinuousSlotToken(fallback)
            ? ContinuousSlotToken
            : fallback;
    }

    private static bool TryParsePositiveStep(string? text, out double mm)
    {
        mm = 0.0;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double inv) && inv != 0)
        {
            mm = Math.Abs(inv);
            return true;
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double cur) && cur != 0)
        {
            mm = Math.Abs(cur);
            return true;
        }

        return false;
    }

    private string FormatSlotText(int index) =>
        IsContinuousSlotToken(_stepSlotValues[index]) ? string.Empty : _stepSlotValues[index];

    private void ActivateStepSlot(int slotIndex)
    {
        ActiveStepSlotIndex = slotIndex;
        _syncingSlotFromIndex = true;
        try
        {
            if (slotIndex == CustomSlotIndex)
            {
                _useSlotOverride = false;
                JogStepIndex = CustomStepIndex;
            }
            else
            {
                string token = _stepSlotValues[slotIndex];
                if (IsContinuousSlotToken(token))
                {
                    _useSlotOverride = false;
                    JogStepIndex = ContinuousIndex;
                }
                else if (TryParsePositiveStep(token, out double mm))
                {
                    int presetIdx = FindPresetIndex(mm);
                    if (presetIdx >= 0)
                    {
                        _useSlotOverride = false;
                        JogStepIndex = presetIdx + 1;
                    }
                    else
                    {
                        _useSlotOverride = true;
                        _slotOverrideIsContinuous = false;
                        _slotOverrideDistance = mm;
                    }
                }
            }
        }
        finally
        {
            _syncingSlotFromIndex = false;
        }

        OnPropertyChanged(nameof(CurrentStepDistance));
        OnPropertyChanged(nameof(IsContinuous));
        OnPropertyChanged(nameof(IsCustomStep));
        OnPropertyChanged(nameof(IsStepUsable));
        OnPropertyChanged(nameof(IsStepSlotCustomSelected));
        OnPropertyChanged(nameof(JogStepSliderIndex));
        OnPropertyChanged(nameof(StepDisplayText));
    }

    private int FindMatchingSlotIndex(int jogStepIndex)
    {
        if (jogStepIndex == CustomStepIndex)
            return CustomSlotIndex;

        if (jogStepIndex == ContinuousIndex)
        {
            for (int i = 0; i < ConfigurableSlotCount; i++)
            {
                if (IsContinuousSlotToken(_stepSlotValues[i]))
                    return i;
            }
            return -1;
        }

        if (jogStepIndex >= 1 && jogStepIndex <= JogSteps.Length)
        {
            double target = JogSteps[jogStepIndex - 1];
            for (int i = 0; i < ConfigurableSlotCount; i++)
            {
                if (!IsContinuousSlotToken(_stepSlotValues[i])
                    && TryParsePositiveStep(_stepSlotValues[i], out double slotMm)
                    && Math.Abs(slotMm - target) < 0.00001)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    private static int FindPresetIndex(double mm)
    {
        for (int i = 0; i < JogSteps.Length; i++)
        {
            if (Math.Abs(JogSteps[i] - mm) < 0.00001)
                return i;
        }
        return -1;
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
    [RelayCommand(CanExecute = nameof(CanOpenProbing))]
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
    [RelayCommand(CanExecute = nameof(IsCenterUsable))]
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
