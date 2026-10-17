/*
 * LathePaletteViewModel.cs - part of ioSender UI library
 *
 * The action the operator is about to take, the numbers it reads, the figure it would cut, and the
 * presses that stack it up or change a step already stacked.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The console's palette: one action — a move, a cut, the spindle, a pause or a note — the numbers that
/// action reads, and the step it makes of them.
/// </summary>
/// <remarks>
/// <para>
/// The action is picked with a button and is the only thing this object decides: which of the numbers
/// on screen are read follows from it (<see cref="NeedsMove"/> and the rest), so the page shows what
/// the press would do instead of offering settings that would do nothing.
/// </para>
/// <para>
/// The figure is the wizard's promise kept: what the action would cut is drawn from the same numbers
/// the step is built from, and each size of that figure is a box on the drawing
/// (<see cref="DimensionFields"/>) rather than a row of fields elsewhere. A move, the spindle, a pause
/// or a note cuts nothing, so it has no figure (<see cref="IsCut"/>) and no boxes.
/// </para>
/// <para>
/// Editing a step is the palette's own business: the step is loaded back onto the page, the add press
/// becomes an apply press, and nothing about the sequence changes until it is applied. Looking at a
/// step is not editing it.
/// </para>
/// </remarks>
public partial class LathePaletteViewModel : ObservableObject
{
    private readonly LatheParametersViewModel _numbers;
    private readonly LatheSequenceViewModel _sequence;
    private readonly ILathePreviewBuilder _previewBuilder;
    private readonly ILocalizationService? _localization;

    /// <summary>The boxes the drawing carries, one per size it can edit.</summary>
    private readonly List<LatheFieldViewModel> _fields;

    /// <summary>The picture of the action's cut, built from the same numbers as the program.</summary>
    private LathePreview _preview = LathePreview.Invalid(0);

    /// <summary>Builds the palette on the console's numbers and the sequence its presses build.</summary>
    /// <param name="numbers">The boxes the action reads.</param>
    /// <param name="sequence">The list an add or an apply changes.</param>
    /// <param name="previewBuilder">The wizard's CAM, which draws the cut the action would make.</param>
    /// <param name="localization">The operator's language, or none before a view has registered one.</param>
    public LathePaletteViewModel(LatheParametersViewModel numbers, LatheSequenceViewModel sequence,
                                 ILathePreviewBuilder previewBuilder, ILocalizationService? localization = null)
    {
        _numbers = numbers ?? throw new ArgumentNullException(nameof(numbers));
        _sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));
        _previewBuilder = previewBuilder ?? throw new ArgumentNullException(nameof(previewBuilder));
        _localization = localization;

        _fields = BuildFields();

        // A number the action reads changes the figure it would cut, so the palette follows the boxes
        // it is set up with rather than being told about each of them.
        _numbers.Changed += (_, _) => Refresh();

        Refresh();
    }

    /// <summary>Raised when the action or a number it reads has changed, so the console catches up.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised with the line the console should show as what it last did.</summary>
    public event EventHandler<string>? StatusChanged;

    // ── The action ──────────────────────────────────────

    /// <summary>What a press of <b>지금 실행</b> or <b>시퀀스에 추가</b> will do.</summary>
    [ObservableProperty]
    private LatheStepType _action = LatheStepType.Facing;

    /// <summary>Whether the chosen action is a rapid move.</summary>
    public bool IsRapid => Action == LatheStepType.Rapid;

    /// <summary>Whether the chosen action is a move at the feed.</summary>
    public bool IsFeed => Action == LatheStepType.Feed;

    /// <summary>Whether the chosen action faces the end.</summary>
    public bool IsFacing => Action == LatheStepType.Facing;

    /// <summary>Whether the chosen action turns an outside diameter.</summary>
    public bool IsTurning => Action == LatheStepType.Turning;

    /// <summary>Whether the chosen action leaves a shoulder standing.</summary>
    public bool IsProfiling => Action == LatheStepType.Profiling;

    /// <summary>Whether the chosen action cuts a groove.</summary>
    public bool IsGrooving => Action == LatheStepType.Grooving;

    /// <summary>Whether the chosen action opens a bore.</summary>
    public bool IsBoring => Action == LatheStepType.Boring;

    /// <summary>Whether the chosen action cuts a thread.</summary>
    public bool IsThreading => Action == LatheStepType.Threading;

    /// <summary>Whether the chosen action starts the spindle.</summary>
    public bool IsSpindleOn => Action == LatheStepType.SpindleOn;

    /// <summary>Whether the chosen action stops the spindle.</summary>
    public bool IsSpindleOff => Action == LatheStepType.SpindleOff;

    /// <summary>Whether the chosen action waits.</summary>
    public bool IsDwell => Action == LatheStepType.Dwell;

    /// <summary>Whether the chosen action writes a note.</summary>
    public bool IsComment => Action == LatheStepType.Comment;

    /// <summary>Whether the action is a positioning move, so its X and Z are read.</summary>
    public bool NeedsMove => IsRapid || IsFeed;

    /// <summary>Whether the action draws a cut, so the picture is shown and its sizes are read.</summary>
    public bool IsCut => IsFacing || IsTurning || IsProfiling || IsGrooving || IsBoring || IsThreading;

    /// <summary>Whether the action's cut has a length along Z (every cut but facing).</summary>
    public bool NeedsLength => IsTurning || IsProfiling || IsGrooving || IsBoring || IsThreading;

    /// <summary>Whether the action names the size at the near end (turning) or the existing bore (boring).</summary>
    public bool NeedsStartDiameter => IsTurning || IsBoring;

    /// <summary>Whether the action names the size at the far end — what makes a taper a taper.</summary>
    public bool NeedsEndDiameter => IsTurning;

    /// <summary>Whether one target diameter stands for the size the cut aims at.</summary>
    public bool NeedsTargetDiameter => IsProfiling || IsGrooving || IsBoring || IsThreading;

    /// <summary>Whether the action takes material off the face.</summary>
    public bool NeedsDepth => IsFacing;

    /// <summary>Whether the action cuts a groove, so its width is read.</summary>
    public bool NeedsGrooveWidth => IsGrooving;

    /// <summary>Whether the action cuts a thread, so its pitch and passes are read.</summary>
    public bool NeedsThread => IsThreading;

    /// <summary>Choose the action; the view's buttons carry one each.</summary>
    [RelayCommand]
    private void SelectAction(string? action)
    {
        if (Enum.TryParse(action, out LatheStepType parsed) && Enum.IsDefined(parsed))
            Action = parsed;
    }

    /// <summary>The action's own name, for the program's title and the button that runs it.</summary>
    public string ActionName => Action switch
    {
        LatheStepType.Rapid => Text("Lathe_ActRapid", "Rapid move"),
        LatheStepType.Feed => Text("Lathe_ActFeed", "Feed move"),
        LatheStepType.Facing => Text("Lathe_OpFacing", "Facing"),
        LatheStepType.Turning => Text("Lathe_OpTurning", "Turning"),
        LatheStepType.Profiling => Text("Lathe_OpProfiling", "Shoulder"),
        LatheStepType.Grooving => Text("Lathe_OpGrooving", "Grooving"),
        LatheStepType.Boring => Text("Lathe_OpBoring", "Boring"),
        LatheStepType.Threading => Text("Lathe_OpThreading", "Threading"),
        LatheStepType.SpindleOn => Text("Lathe_ActSpindleOn", "Spindle on"),
        LatheStepType.SpindleOff => Text("Lathe_ActSpindleOff", "Spindle stop"),
        LatheStepType.Dwell => Text("Lathe_ActDwell", "Dwell"),
        _ => Text("Lathe_ActComment", "Note"),
    };

    // ── What the action adds up to ──────────────────────

    /// <summary>The picture of the action's cut. Drawn by the view, not turned into pixels here.</summary>
    public LathePreview Preview => _preview;

    /// <summary>The boxes the drawing carries, one per size the operator can change.</summary>
    public IReadOnlyList<LatheFieldViewModel> DimensionFields => _fields;

    /// <summary>The step the finished part is drawn in, for the view.</summary>
    public int LastStepIndex => _preview.LastStageIndex;

    /// <summary>The numbers the action and the settings are read from.</summary>
    public LatheParameters Parameters => _numbers.Parameters;

    /// <summary>The cut the chosen action makes, or facing when it makes none (the drawing is hidden).</summary>
    public LatheOperation Operation => Action switch
    {
        LatheStepType.Turning => LatheOperation.Turning,
        LatheStepType.Profiling => LatheOperation.Profiling,
        LatheStepType.Grooving => LatheOperation.Grooving,
        LatheStepType.Boring => LatheOperation.Boring,
        LatheStepType.Threading => LatheOperation.Threading,
        _ => LatheOperation.Facing,
    };

    /// <summary>
    /// The cut the chosen action makes, or <c>null</c> when it makes none — a move, the spindle, a pause
    /// or a note leaves the material alone, so there is no line for the picture to aim at.
    /// </summary>
    public LatheOperation? Cut => Action switch
    {
        LatheStepType.Facing => LatheOperation.Facing,
        LatheStepType.Turning => LatheOperation.Turning,
        LatheStepType.Profiling => LatheOperation.Profiling,
        LatheStepType.Grooving => LatheOperation.Grooving,
        LatheStepType.Boring => LatheOperation.Boring,
        LatheStepType.Threading => LatheOperation.Threading,
        _ => null,
    };

    /// <summary>Rebuilds the figure from the numbers on screen and tells whoever listens.</summary>
    public void Refresh()
    {
        _preview = _previewBuilder.Build(Operation, Parameters);
        PlaceFields();

        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(LastStepIndex));

        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ── The step the action makes ───────────────────────

    /// <summary>
    /// The step the current action and numbers make, or <c>null</c> when the press would do nothing: a
    /// move with no axis named is refused with a word rather than added as an empty rapid.
    /// </summary>
    public LatheStep? TryBuild()
    {
        LatheStep step = Build();

        if (NeedsMove && step.X is null && step.Z is null)
        {
            Say(Text("Lathe_MoveNeedsAxis", "A move needs an X, a Z, or both."));
            return null;
        }

        return step;
    }

    /// <summary>The step the current action makes out of the numbers on screen.</summary>
    public LatheStep Build() => Action switch
    {
        LatheStepType.Rapid => LatheStep.Rapid(Move(_numbers.MoveX), Move(_numbers.MoveZ)),
        LatheStepType.Feed => LatheStep.Feed(Move(_numbers.MoveX), Move(_numbers.MoveZ)),
        LatheStepType.Facing => LatheStep.Facing(_numbers.Depth),
        LatheStepType.Turning => LatheStep.Turning(_numbers.StartDiameter, _numbers.EndDiameter, _numbers.Length),
        LatheStepType.Profiling => LatheStep.Profiling(_numbers.TargetDiameter, _numbers.Length),
        LatheStepType.Grooving => LatheStep.Grooving(_numbers.TargetDiameter, _numbers.Length, _numbers.GrooveWidth),
        LatheStepType.Boring => LatheStep.Boring(_numbers.StartDiameter, _numbers.TargetDiameter, _numbers.Length),
        LatheStepType.Threading =>
            LatheStep.Threading(_numbers.TargetDiameter, _numbers.Pitch, _numbers.Length, _numbers.ThreadPasses),
        LatheStepType.SpindleOn => LatheStep.SpindleOn(_numbers.ActionRpm, _numbers.ActionClockwise),
        LatheStepType.SpindleOff => LatheStep.SpindleOff(),
        LatheStepType.Dwell => LatheStep.Dwell(_numbers.DwellSeconds),
        _ => LatheStep.Comment(_numbers.CommentText),
    };

    /// <summary>
    /// Writes a step's own action and numbers back onto the page — what editing a step loads. Only the
    /// numbers that action reads are touched, so editing a pause does not blank out the diameters a turn
    /// was set up with.
    /// </summary>
    /// <param name="step">The step to load.</param>
    public void Load(LatheStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        Action = step.Type;

        if (NeedsMove)
        {
            _numbers.MoveX = Axis(step.X);
            _numbers.MoveZ = Axis(step.Z);
        }

        if (NeedsStartDiameter)
            _numbers.StartDiameter = step.StartDiameter;
        if (NeedsEndDiameter)
            _numbers.EndDiameter = step.EndDiameter;
        if (NeedsTargetDiameter)
            _numbers.TargetDiameter = step.TargetDiameter;
        if (NeedsLength)
            _numbers.Length = step.Length;
        if (NeedsDepth)
            _numbers.Depth = step.Depth;
        if (NeedsGrooveWidth)
            _numbers.GrooveWidth = step.GrooveWidth;

        if (NeedsThread)
        {
            _numbers.Pitch = step.Pitch;
            _numbers.ThreadPasses = step.ThreadPasses;
        }

        if (IsSpindleOn)
        {
            _numbers.ActionRpm = step.SpindleRpm;
            _numbers.ActionClockwise = step.Clockwise;
        }

        if (IsDwell)
            _numbers.DwellSeconds = step.DwellSeconds;

        if (IsComment)
            _numbers.CommentText = step.Text ?? string.Empty;
    }

    /// <summary>An axis as the palette's box shows it, or empty when the move does not set it.</summary>
    private static string Axis(double? value) =>
        value is double given ? given.ToString("0.###", CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>An axis as the operator typed it, or <c>null</c> when the box is empty or unreadable.</summary>
    private static double? Move(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value)
            ? value
            : null;

    // ── Stacking the action up ──────────────────────────

    /// <summary>
    /// Stack the action up as a step of the sequence. The list rebuilds the program from it, so the
    /// operator sees the GCode the press added before anything runs.
    /// </summary>
    [RelayCommand]
    private void AddStep()
    {
        if (TryBuild() is not LatheStep step)
            return;

        _sequence.Add(step);
        Say(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_AddedFormat", "'{0}' is added to the sequence."), ActionName));
    }

    // ── Editing a step ──────────────────────────────────

    /// <summary>
    /// The step the console is changing, or <c>null</c> when a press adds a new one.
    /// </summary>
    /// <remarks>
    /// Editing loads the step's own action and numbers back onto the page — the operator fixes the
    /// number they are looking at rather than retyping the whole action — and the add press becomes an
    /// apply press until the edit is applied or cancelled. Nothing about the sequence changes until
    /// then, so looking at a step is not editing it.
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private LatheStepViewModel? _editingStep;

    /// <summary>Whether a step is being changed rather than a new one being added.</summary>
    public bool IsEditing => EditingStep is not null;

    /// <summary>
    /// Load a step of the sequence back onto the page to change it: its action is picked, its own
    /// numbers go into the boxes, and the add press becomes an apply press. The row is marked as the one
    /// being edited, so the operator can see which step the page belongs to.
    /// </summary>
    [RelayCommand]
    private void EditStep(LatheStepViewModel? step)
    {
        if (step is null)
            return;

        Load(step.Step);
        EditingStep = step;

        Say(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_EditingFormat", "Editing step {0} — change the numbers and press apply."),
            step.Number));
    }

    /// <summary>Put the changed numbers back where the step stands, in its own place in the order.</summary>
    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void ApplyEdit()
    {
        if (EditingStep is not { } target || TryBuild() is not LatheStep step)
            return;

        int number = target.Number;

        _sequence.Replace(target, step);
        EditingStep = null;

        Say(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_EditedFormat", "Step {0} is updated."), number));
    }

    /// <summary>Leave the step as it was and go back to adding: what was typed onto the page is dropped.</summary>
    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void CancelEdit()
    {
        EditingStep = null;
        Say(string.Empty);
    }

    /// <summary>The edit commands only exist while a step is being edited.</summary>
    partial void OnEditingStepChanged(LatheStepViewModel? value)
    {
        ApplyEditCommand.NotifyCanExecuteChanged();
        CancelEditCommand.NotifyCanExecuteChanged();
    }

    // ── Rebuilding ──────────────────────────────────────

    /// <summary>
    /// The action changed: every member read off it is announced, and the figure is redrawn — what the
    /// next press would cut is what is on screen.
    /// </summary>
    partial void OnActionChanged(LatheStepType value)
    {
        OnPropertyChanged(nameof(IsRapid));
        OnPropertyChanged(nameof(IsFeed));
        OnPropertyChanged(nameof(IsFacing));
        OnPropertyChanged(nameof(IsTurning));
        OnPropertyChanged(nameof(IsProfiling));
        OnPropertyChanged(nameof(IsGrooving));
        OnPropertyChanged(nameof(IsBoring));
        OnPropertyChanged(nameof(IsThreading));
        OnPropertyChanged(nameof(IsSpindleOn));
        OnPropertyChanged(nameof(IsSpindleOff));
        OnPropertyChanged(nameof(IsDwell));
        OnPropertyChanged(nameof(IsComment));
        OnPropertyChanged(nameof(NeedsMove));
        OnPropertyChanged(nameof(IsCut));
        OnPropertyChanged(nameof(NeedsLength));
        OnPropertyChanged(nameof(NeedsStartDiameter));
        OnPropertyChanged(nameof(NeedsEndDiameter));
        OnPropertyChanged(nameof(NeedsTargetDiameter));
        OnPropertyChanged(nameof(NeedsDepth));
        OnPropertyChanged(nameof(NeedsGrooveWidth));
        OnPropertyChanged(nameof(NeedsThread));
        OnPropertyChanged(nameof(ActionName));
        Refresh();
    }

    /// <summary>
    /// The boxes, each wrapping the number it edits. Built once, so a box the operator is typing in
    /// survives the action being changed and the drawing being rebuilt.
    /// </summary>
    private List<LatheFieldViewModel> BuildFields() =>
    [
        new(LatheField.StockDiameter, () => Text("Lathe_FldStock", "Stock"),
            () => _numbers.StockDiameter, value => _numbers.StockDiameter = value),
        new(LatheField.StartDiameter, () => Text("Lathe_FldStart", "Start"),
            () => _numbers.StartDiameter, value => _numbers.StartDiameter = value),
        new(LatheField.EndDiameter, () => Text("Lathe_FldEnd", "End"),
            () => _numbers.EndDiameter, value => _numbers.EndDiameter = value),
        new(LatheField.TargetDiameter, () => Text("Lathe_FldTarget", "Target"),
            () => _numbers.TargetDiameter, value => _numbers.TargetDiameter = value),
        new(LatheField.Length, () => Text("Lathe_FldLength", "Length"),
            () => _numbers.Length, value => _numbers.Length = value),
        new(LatheField.Depth, () => Text("Lathe_FldDepth", "Depth"),
            () => _numbers.Depth, value => _numbers.Depth = value),
        new(LatheField.GrooveWidth, () => Text("Lathe_FldGroove", "Groove"),
            () => _numbers.GrooveWidth, value => _numbers.GrooveWidth = value),
    ];

    /// <summary>Tells each box where its dimension line is in the picture just rebuilt.</summary>
    private void PlaceFields()
    {
        foreach (LatheFieldViewModel field in _fields)
        {
            LatheDimension? dimension = _preview.Dimensions.FirstOrDefault(d => d.Field == field.Field);

            if (dimension is null)
                field.Unplace();
            else
                field.Place(dimension);
        }
    }

    /// <summary>Says what the console last did, in the one line the operator reads.</summary>
    private void Say(string text) => StatusChanged?.Invoke(this, text);

    /// <summary>
    /// A UI string in the operator's language. The console's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — falling back to
    /// English where no UI framework registered a service.
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
