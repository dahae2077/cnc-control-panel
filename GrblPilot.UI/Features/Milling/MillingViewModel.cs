/*
 * MillingViewModel.cs - part of ioSender UI library
 *
 * The milling screen: one page where the operator picks an operation, sees it drawn, adds it to the job,
 * and traces the job above the stock before handing it to the run.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Milling;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// One step of the drawing's manual: where it sits in the sequence, and what to call it.
/// </summary>
/// <remarks>
/// The index is the step's own place in <see cref="MillingPreview.Stages"/>, which is what the drawing
/// control needs to know which step to draw — the caption is only for the operator.
/// </remarks>
public sealed record MillingStep(int Index, string Caption)
{
    /// <summary>The step's number as the operator counts them, from one.</summary>
    public int Number => Index + 1;
}

/// <summary>
/// The milling screen — a small CAM in one page: an operation and its numbers, the job those numbers add
/// up to, the picture of what will be cut, and the one run that traces it above the stock.
/// </summary>
/// <remarks>
/// <para>
/// There are no steps to walk through: everything the job is made of is on the page at once, and the
/// operator fills it in whatever order suits the work. What used to be a conversation is now a panel —
/// the recommendation fills the numbers in place, the safety gate lists what is wrong beside the run, and
/// the job's operations accumulate in a list the operator can take apart.
/// </para>
/// <para>
/// Both the picture and the program are rebuilt as a number changes, because the screen's promise is that
/// what is on screen <em>is</em> what will run. The generator and the preview builder are both pure and
/// share one pass and level schedule (<see cref="MillingGeometry"/>), so the two cannot disagree.
/// </para>
/// <para>
/// The screen does not cut: the air run is its own move, and the cut is handed to the one cycle-start
/// control the shell has (<see cref="IJobRunner.LoadProgram"/>) after the operator has seen it in the
/// listing — which is the screen the load hands them to.
/// </para>
/// </remarks>
public partial class MillingViewModel : ObservableObject
{
    private readonly MillingSetup _setup;
    private readonly MillingMachine _machine;
    private readonly MillingRun _run;
    private readonly MillingAdvisor _advisor;
    private readonly IMillingProgramGenerator _generator;
    private readonly IMillingPreviewBuilder _previews;
    private readonly IMillingNarrator _narrator;
    private readonly IJobRunner _jobs;
    private readonly ILocalizationService? _localization;
    private readonly IShellNavigation? _navigation;
    private readonly IUiDispatcher _dispatcher;

    /// <summary>
    /// The boxes the drawing carries, one per size it can edit. Built once: each box wraps the parameter
    /// it edits, so the drawing only has to say where the dimension for it stands.
    /// </summary>
    private readonly List<MillingFieldViewModel> _fields;

    /// <summary>The program the screen shows: the job's when it has operations, the draft's otherwise.</summary>
    private MillingProgram _program = MillingProgram.Invalid(MillingError.InvalidDimensions);

    /// <summary>The program the operation being edited makes — what "작업 추가" would put in the job.</summary>
    private MillingProgram _draftProgram = MillingProgram.Invalid(MillingError.InvalidDimensions);

    /// <summary>The picture of the operation being edited, built from the same numbers as its program.</summary>
    private MillingPreview _preview = MillingPreview.Invalid();

    /// <summary>The picture of the job as it stands — every operation on the one block.</summary>
    private MillingPreview _jobPreview = MillingPreview.Invalid();

    /// <summary>The steps of the operation being edited, named for the operator.</summary>
    private IReadOnlyList<MillingStep> _steps = [];

    /// <summary>The operations that have joined the job, as the list shows them.</summary>
    private IReadOnlyList<MillingJobEntry> _entries = [];

    /// <summary>What stands between the job and the air run, in the operator's words.</summary>
    private IReadOnlyList<string> _issues = [];

    /// <summary>The recommendation on offer, or null once a number has been changed by hand.</summary>
    private MillingAdvice? _advice;

    /// <summary>Whether the numbers are being written by the recommendation rather than by the operator.</summary>
    private bool _applying;

    /// <summary>How many edits have been made — an air run only counts for the edits it was made on.</summary>
    private int _edits;

    /// <summary>The edit count the last finished air run was made on, or -1 when there is none.</summary>
    private int _airRunAt = -1;

    /// <summary>
    /// The row the drawing is holding for a change, or -1 while the screen is drafting the next operation.
    /// </summary>
    private int _editingIndex = -1;

    /// <summary>The row whose numbers are open for an edit in place, or -1 when none is.</summary>
    private int _inlineIndex = -1;

    /// <summary>
    /// Whether the screen itself is writing the numbers — recalling an operation. It silences the rebuild
    /// each box would otherwise start, because a recall is one change, not fifteen.
    /// </summary>
    private bool _loading;

    /// <summary>
    /// Builds the screen. The advisor, the CAM, the preview and the narrator are Core's; the job runner is
    /// the one thing in the app that streams lines to a controller.
    /// </summary>
    public MillingViewModel(MillingAdvisor advisor, IMillingProgramGenerator generator,
                            IMillingPreviewBuilder previewBuilder, IMillingNarrator narrator,
                            IJobRunner jobs, IMachineState machine, IAppConfigService? config = null,
                            IUiDispatcher? dispatcher = null, ILocalizationService? localization = null,
                            IShellNavigation? navigation = null)
    {
        _advisor = advisor ?? throw new ArgumentNullException(nameof(advisor));
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _previews = previewBuilder ?? throw new ArgumentNullException(nameof(previewBuilder));
        _narrator = narrator ?? throw new ArgumentNullException(nameof(narrator));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        ArgumentNullException.ThrowIfNull(machine);

        _localization = localization;
        _navigation = navigation;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _fields = BuildFields();

        _setup = new MillingSetup(SpindleControl(config));
        _machine = new MillingMachine(machine, jobs);
        _run = new MillingRun(_machine, generator, narrator,
            Math.Max(0, config?.GetDouble("Milling", "AirRunHeight", MillingAirRun.DefaultHeight)
                        ?? MillingAirRun.DefaultHeight), Context);

        _run.Said += (_, text) => _dispatcher.Post(() => Status = text);
        _run.Changed += (_, _) => _dispatcher.Post(NotifyRun);
        _run.Finished += (_, _) => _dispatcher.Post(Ended);

        Rebuild();
    }

    // ── What is being cut ───────────────────────────────

    /// <summary>The pattern to cut. Facing by default: it is what a faced part starts with.</summary>
    [ObservableProperty]
    private MillingOperation _operation = MillingOperation.Face;

    /// <summary>Whether the chosen operation is a facing pass.</summary>
    public bool IsFace => Operation == MillingOperation.Face;

    /// <summary>Whether the chosen operation is a rectangular pocket.</summary>
    public bool IsRectangularPocket => Operation == MillingOperation.RectangularPocket;

    /// <summary>Whether the chosen operation is a round pocket (a hole).</summary>
    public bool IsCircularPocket => Operation == MillingOperation.CircularPocket;

    /// <summary>Whether the chosen operation cuts a straight slot.</summary>
    public bool IsSlot => Operation == MillingOperation.Slot;

    /// <summary>Whether the chosen operation profiles the part out of the stock.</summary>
    public bool IsContour => Operation == MillingOperation.Contour;

    /// <summary>Whether the chosen operation peck drills a hole.</summary>
    public bool IsDrill => Operation == MillingOperation.Drill;

    /// <summary>Whether the operation rasters an area, so the stepover between passes is read.</summary>
    public bool NeedsStepOver => IsFace || IsRectangularPocket || IsCircularPocket;

    /// <summary>Whether the operation pecks, so how deep one peck goes is read.</summary>
    public bool NeedsPeck => IsDrill;

    /// <summary>Choose the operation; the view's buttons carry one each.</summary>
    [RelayCommand]
    private void SelectOperation(string? operation)
    {
        if (Enum.TryParse(operation, out MillingOperation parsed) && Enum.IsDefined(parsed))
            Operation = parsed;
    }

    // ── The stock, the cutter and the material ──────────

    /// <summary>Size of the block along X, in millimetres.</summary>
    [ObservableProperty]
    private double _stockWidth = 100;

    /// <summary>Size of the block along Y, in millimetres.</summary>
    [ObservableProperty]
    private double _stockHeight = 50;

    /// <summary>Thickness of the block, in millimetres.</summary>
    [ObservableProperty]
    private double _stockThickness = 20;

    /// <summary>Diameter of the cutter in the spindle, in millimetres.</summary>
    [ObservableProperty]
    private double _toolDiameter = 6;

    /// <summary>What kind of cutter is in the spindle.</summary>
    [ObservableProperty]
    private MillingToolKind _toolKind = MillingToolKind.EndMill;

    /// <summary>Whether the cutter is an end mill.</summary>
    public bool IsEndMill => ToolKind == MillingToolKind.EndMill;

    /// <summary>Whether the cutter is a V-bit.</summary>
    public bool IsVBit => ToolKind == MillingToolKind.VBit;

    /// <summary>Whether the cutter is a drill.</summary>
    public bool IsDrillTool => ToolKind == MillingToolKind.Drill;

    /// <summary>Choose the cutter kind; the view's buttons carry one each.</summary>
    [RelayCommand]
    private void SelectToolKind(string? kind)
    {
        if (Enum.TryParse(kind, out MillingToolKind parsed) && Enum.IsDefined(parsed))
            ToolKind = parsed;
    }

    /// <summary>The material the recommendation is worked out for.</summary>
    [ObservableProperty]
    private MillingMaterial _material = MillingMaterial.Aluminium;

    /// <summary>Whether the material is aluminium.</summary>
    public bool IsAluminium => Material == MillingMaterial.Aluminium;

    /// <summary>Whether the material is wood.</summary>
    public bool IsWood => Material == MillingMaterial.Wood;

    /// <summary>Whether the material is MDF.</summary>
    public bool IsMdf => Material == MillingMaterial.Mdf;

    /// <summary>Whether the material is acrylic.</summary>
    public bool IsAcrylic => Material == MillingMaterial.Acrylic;

    /// <summary>Whether the material is brass.</summary>
    public bool IsBrass => Material == MillingMaterial.Brass;

    /// <summary>Choose the material; the view's buttons carry one each.</summary>
    [RelayCommand]
    private void SelectMaterial(string? material)
    {
        if (Enum.TryParse(material, out MillingMaterial parsed) && Enum.IsDefined(parsed))
            Material = parsed;
    }

    // ── The numbers the operation is cut with ───────────

    /// <summary>Width of the area along X (facing, rectangular pocket) or of the part (contour).</summary>
    [ObservableProperty]
    private double _width = 100;

    /// <summary>Height of the area along Y (facing, rectangular pocket) or of the part (contour).</summary>
    [ObservableProperty]
    private double _height = 50;

    /// <summary>Diameter of the hole (round pocket).</summary>
    [ObservableProperty]
    private double _diameter = 20;

    /// <summary>How long the slot runs along X.</summary>
    [ObservableProperty]
    private double _slotLength = 30;

    /// <summary>How deep to cut below the stock's top.</summary>
    [ObservableProperty]
    private double _depth = 2;

    /// <summary>How deep one peck goes before the tool comes out to clear its chips (drilling).</summary>
    [ObservableProperty]
    private double _peckDepth = 2;

    /// <summary>How much to take off in one depth level.</summary>
    [ObservableProperty]
    private double _stepDown = 1;

    /// <summary>Stepover between passes, as a percentage of the tool diameter.</summary>
    [ObservableProperty]
    private double _stepOverPercent = 50;

    /// <summary>Cutting feed, in millimetres per minute.</summary>
    [ObservableProperty]
    private double _feed = 300;

    /// <summary>Feed used while entering the material, in millimetres per minute.</summary>
    [ObservableProperty]
    private double _plungeFeed = 100;

    /// <summary>Height the tool clears at between passes.</summary>
    [ObservableProperty]
    private double _safeZ = 5;

    /// <summary>Spindle speed the program turns on, in rpm. Zero leaves the spindle alone.</summary>
    [ObservableProperty]
    private double _spindleRpm;

    // ── What the numbers add up to ──────────────────────

    /// <summary>The picture of the operation being edited — the one that carries the dimension boxes.</summary>
    public MillingPreview Preview => _preview;

    /// <summary>The picture of the job as it stands: every operation on the one block.</summary>
    public MillingPreview JobPreview => _jobPreview;

    /// <summary>Whether the job has an operation to trace or load.</summary>
    public bool HasJob => _setup.Job.Operations.Count > 0;

    /// <summary>The block the job is cut out of — what the job's picture draws around the paths.</summary>
    public MillingStock Stock => _setup.Stock;

    /// <summary>The operations that have joined the job, in cutting order.</summary>
    public IReadOnlyList<MillingJobEntry> Entries => _entries;

    /// <summary>What the job is, in one line: the stock, the operations and who turns the spindle.</summary>
    public string PlanText => _narrator.Plan(_setup.Job);

    /// <summary>The steps of the operation being edited, as the operator reads them.</summary>
    public IReadOnlyList<MillingStep> Steps => _steps;

    /// <summary>The step the finished work is drawn in, for the large view.</summary>
    public int LastStepIndex => _preview.LastStageIndex;

    /// <summary>
    /// The boxes the drawing carries: one per size the operator can change, placed on the dimension line
    /// the preview drew for it. A size this operation has no dimension for is simply not shown.
    /// </summary>
    public IReadOnlyList<MillingFieldViewModel> DimensionFields => _fields;

    /// <summary>The generated program, one line per row — what the operator reviews before loading it.</summary>
    public string Program => _program.Lines.Count > 0
        ? string.Join(Environment.NewLine, _program.Lines)
        : Text("Milling_PreviewEmpty", "Nothing to generate yet.");

    /// <summary>What the program will do, in one line: how many operations, how many levels, how long.</summary>
    public string Summary => _narrator.Summary(_program);

    /// <summary>Why there is no program, or empty while there is one.</summary>
    public string Error => _program.Error switch
    {
        MillingError.InvalidDimensions =>
            Text("Milling_InvalidDimensions", "Every dimension, feed and step has to be greater than zero."),

        MillingError.ToolDoesNotFit =>
            Text("Milling_ToolDoesNotFit", "The tool is wider than the pocket: nothing could be cleared."),

        _ => string.Empty,
    };

    /// <summary>The recommendation as the narrator said it, or empty until one has been asked for.</summary>
    [ObservableProperty]
    private string _adviceText = string.Empty;

    /// <summary>Whether a recommendation is on offer — the "더 천천히" button reads it.</summary>
    public bool HasAdvice => _advice is not null;

    /// <summary>What stands between the job and the air run, in the operator's words.</summary>
    public IReadOnlyList<string> SafetyIssues => _issues;

    /// <summary>Whether the gate found nothing to say — the panel says so instead of leaving a blank.</summary>
    public bool SafetyClear => HasJob && _issues.Count == 0;

    // ── The run ─────────────────────────────────────────

    /// <summary>What the air run is doing — the panel's colour and its buttons read it.</summary>
    public MillingRunState RunState => _run.State;

    /// <summary>Whether the sender is in the middle of the air run.</summary>
    public bool IsRunning => _run.IsRunning;

    /// <summary>The air run's progress, in the lifted program's own lines.</summary>
    public string Progress => _run.Progress;

    /// <summary>The air run in flight, for a scenario that waits for the machine to finish. Null when idle.</summary>
    public Task? ActiveRun => _run.Active;

    /// <summary>Whether the job has been traced above the stock since it was last changed.</summary>
    public bool AirRunDone => _airRunAt >= 0 && _airRunAt == _edits;

    /// <summary>Whether the job may be traced now.</summary>
    public bool CanStartAirRun => _run.CanStartAirRun(_setup.Job);

    /// <summary>Whether the job may be loaded; an invalid program, or a blocked gate, clears the job for nothing.</summary>
    public bool CanLoad => HasJob && _program.IsValid && !_run.IsRunning && _run.Check(MillingSafetyPhase.Cut).CanStart;

    /// <summary>What the screen last did — the note that tells the operator where the program went.</summary>
    [ObservableProperty]
    private string _status = string.Empty;

    /// <summary>Whether the operator says the spindle is running — the manual policy's confirmation.</summary>
    [ObservableProperty]
    private bool _spindleConfirmed;

    // ── What the buttons do ─────────────────────────────

    /// <summary>
    /// Fills the numbers with the recommendation for this material and cutter. The numbers on screen are
    /// what will be cut, so the advice is written straight into them and read back in a sentence.
    /// </summary>
    [RelayCommand]
    private void Recommend()
    {
        MillingAdvice advice = _advisor.Recommend(Operation, Material, _setup.Tool, Parameters);

        Apply(advice);

        MillingSafetyIssue? blocking = advice.Issues.FirstOrDefault(
            issue => issue.Severity == MillingSafetySeverity.Blocking);

        Status = blocking is null ? string.Empty : _narrator.Explain(blocking);
    }

    /// <summary>Recommends the same cut slower: a smaller step-down and the feeds in proportion.</summary>
    [RelayCommand(CanExecute = nameof(HasAdvice))]
    private void Slower()
    {
        if (_advice is MillingAdvice advice)
            Apply(MillingSetup.Slower(advice, Parameters));
    }

    /// <summary>
    /// Puts the operation being edited into the job — or, when the drawing is holding one of the job's
    /// own, puts it back where it came from. One button for both, because the numbers on screen are what
    /// will be cut either way.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAddOperation))]
    private void AddOperation()
    {
        if (IsEditing)
        {
            int index = _editingIndex;

            if (!_setup.ReplaceAt(index, Operation, Parameters))
                return;

            _editingIndex = -1;

            Status = string.Format(CultureInfo.CurrentCulture,
                Text("Milling_ChangedFormat", "Operation {0} was changed. {1} operation(s) in the job."),
                index + 1, _setup.Job.Operations.Count);
        }
        else
        {
            _setup.Add(Operation, Parameters);

            Status = string.Format(CultureInfo.CurrentCulture,
                Text("Milling_AddedFormat", "'{0}' was added to the job. {1} operation(s) now."),
                OperationName, _setup.Job.Operations.Count);
        }

        Rebuild();
    }

    /// <summary>Whether the operation being edited can join the job.</summary>
    public bool CanAddOperation => _draftProgram.IsValid && !_run.IsRunning;

    /// <summary>Puts the operation added last into the job a second time.</summary>
    [RelayCommand(CanExecute = nameof(CanRepeatOperation))]
    private void RepeatOperation()
    {
        if (!_setup.Repeat())
            return;

        Status = string.Empty;
        Rebuild();
    }

    /// <summary>Whether there is an operation to repeat.</summary>
    public bool CanRepeatOperation => _setup.Last is not null && !_run.IsRunning;

    // ── The job list, row by row ────────────────────────

    /// <summary>Whether the drawing is holding one of the job's operations — "고치기", not "추가".</summary>
    public bool IsEditing => _editingIndex >= 0;

    /// <summary>Which operation the drawing is holding, in the operator's words. Empty while drafting.</summary>
    public string EditingText => IsEditing
        ? string.Format(CultureInfo.CurrentCulture,
            Text("Milling_EditingFormat", "Operation {0} is on the drawing. Change what is wrong, then press 'Save change'."),
            _editingIndex + 1)
        : string.Empty;

    /// <summary>Whether one row's numbers are open for an edit in place.</summary>
    public bool IsInlineEditing => _inlineIndex >= 0;

    /// <summary>The depth the open row is being changed to.</summary>
    [ObservableProperty]
    private double _inlineDepth;

    /// <summary>The one-pass depth the open row is being changed to.</summary>
    [ObservableProperty]
    private double _inlineStepDown;

    /// <summary>The feed the open row is being changed to.</summary>
    [ObservableProperty]
    private double _inlineFeed;

    /// <summary>Whether the open row's numbers are numbers a cut can be made from.</summary>
    public bool CanApplyInline => IsInlineEditing && InlineDepth > 0 && InlineStepDown > 0 && InlineFeed > 0;

    /// <summary>
    /// Puts one of the job's operations back on the drawing, with the cutter it was cut with, so the
    /// operator can change the pattern or a size and save it over the row it came from.
    /// </summary>
    /// <param name="index">The operation's place in the cutting order.</param>
    [RelayCommand]
    private void EditOperation(int index)
    {
        if (index < 0 || index >= _setup.Job.Operations.Count)
            return;

        MillingOperationSpec spec = _setup.Job.Operations[index];

        _editingIndex = index;
        _inlineIndex = -1;
        _advice = null;
        AdviceText = string.Empty;

        _loading = true;

        try
        {
            Operation = spec.Operation;
            ToolKind = spec.Tool.Kind;
            ToolDiameter = spec.Tool.Diameter;

            MillingParameters p = spec.Parameters;

            Width = p.Width;
            Height = p.Height;
            Diameter = p.Diameter;
            SlotLength = p.SlotLength;
            Depth = p.Depth;
            PeckDepth = p.PeckDepth;
            StepDown = p.StepDown;
            StepOverPercent = p.StepOverPercent;
            Feed = p.FeedRate;
            PlungeFeed = p.PlungeFeedRate;
            SafeZ = p.SafeZ;
            SpindleRpm = p.SpindleRpm;
        }
        finally
        {
            _loading = false;
        }

        Status = EditingText;
        Rebuild(touched: false);
    }

    /// <summary>Lets the operation on the drawing go and leaves the job as it was.</summary>
    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void CancelEdit()
    {
        _editingIndex = -1;
        Status = string.Empty;
        Rebuild(touched: false);
    }

    /// <summary>Moves an operation one place earlier in the cutting order.</summary>
    /// <param name="index">The operation's place now.</param>
    [RelayCommand]
    private void MoveOperationUp(int index) => MoveOperation(index, -1);

    /// <summary>Moves an operation one place later in the cutting order.</summary>
    /// <param name="index">The operation's place now.</param>
    [RelayCommand]
    private void MoveOperationDown(int index) => MoveOperation(index, 1);

    /// <summary>Swaps one operation with its neighbour; the row being edited moves with it.</summary>
    private void MoveOperation(int index, int delta)
    {
        int to = index + delta;

        if (!_setup.Move(index, to))
            return;

        _editingIndex = Follow(index, to, _editingIndex);
        _inlineIndex = Follow(index, to, _inlineIndex);

        Status = string.Empty;
        Rebuild();
    }

    /// <summary>Where a row's index lands once two neighbouring rows have swapped.</summary>
    private static int Follow(int from, int to, int index) =>
        index == from ? to : index == to ? from : index;

    /// <summary>
    /// Opens one row's numbers for an edit in place — a depth or a feed that was simply mistyped, without
    /// rebuilding the operation on the drawing.
    /// </summary>
    /// <param name="index">The operation's place in the cutting order.</param>
    [RelayCommand]
    private void EditRow(int index)
    {
        if (index < 0 || index >= _setup.Job.Operations.Count)
            return;

        MillingParameters p = _setup.Job.Operations[index].Parameters;

        _editingIndex = -1;
        _inlineIndex = index;
        InlineDepth = p.Depth;
        InlineStepDown = p.StepDown;
        InlineFeed = p.FeedRate;

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Milling_InlineFormat", "Changing the numbers of operation {0} in the list."), index + 1);

        Rebuild(touched: false);
    }

    /// <summary>Takes the open row's numbers into the job, keeping its pattern and its cutter.</summary>
    [RelayCommand(CanExecute = nameof(CanApplyInline))]
    private void ApplyInline()
    {
        if (_inlineIndex < 0)
            return;

        int index = _inlineIndex;

        MillingParameters parameters = _setup.Job.Operations[index].Parameters with
        {
            Depth = InlineDepth,
            StepDown = InlineStepDown,
            FeedRate = InlineFeed,
        };

        if (!_setup.Retune(index, parameters))
            return;

        _inlineIndex = -1;

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Milling_RetunedFormat", "Operation {0} was changed."), index + 1);

        Rebuild();
    }

    /// <summary>Throws the open row's numbers away and leaves the job as it was.</summary>
    [RelayCommand]
    private void CancelInline()
    {
        _inlineIndex = -1;
        Status = string.Empty;
        Rebuild(touched: false);
    }

    /// <summary>Takes one operation back out of the job.</summary>
    /// <param name="index">The operation's place in the cutting order.</param>
    [RelayCommand]
    private void RemoveOperation(int index)
    {
        if (!_setup.RemoveAt(index))
            return;

        _editingIndex = _editingIndex == index ? -1 : _editingIndex > index ? _editingIndex - 1 : _editingIndex;
        _inlineIndex = _inlineIndex == index ? -1 : _inlineIndex > index ? _inlineIndex - 1 : _inlineIndex;

        Status = string.Empty;
        Rebuild();
    }

    /// <summary>Empties the job; the stock and the cutter stay as they are.</summary>
    [RelayCommand]
    private void ClearJob()
    {
        _setup.Clear();
        _editingIndex = -1;
        _inlineIndex = -1;
        Status = string.Empty;
        Rebuild();
    }

    /// <summary>Traces the job above the stock — gate first, then the lifted program.</summary>
    [RelayCommand(CanExecute = nameof(CanStartAirRun))]
    private void StartAirRun()
    {
        Status = string.Empty;
        _run.TryStartAirRun(_setup.Job, ProgramName(Text("Milling_AirRun", "Air run")));
    }

    /// <summary>Holds the air run where the machine stands.</summary>
    [RelayCommand]
    private Task PauseRunAsync(CancellationToken ct) => _run.PauseAsync(ct);

    /// <summary>Carries on from a hold.</summary>
    [RelayCommand]
    private Task ResumeRunAsync(CancellationToken ct) => _run.ResumeAsync(ct);

    /// <summary>Stops the air run.</summary>
    [RelayCommand]
    private Task StopRunAsync(CancellationToken ct) => _run.StopAsync(ct);

    /// <summary>
    /// Put the job's program into the job, where it becomes the loaded program: the listing and the
    /// toolpath show it and the main screen's cycle start runs it. The shell is then asked for that screen.
    /// </summary>
    /// <remarks>
    /// Loading rather than running: the machine must not start cutting because a button was pressed on
    /// this screen. The operator still starts the run from the one cycle-start control the shell has.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private void LoadIntoJob()
    {
        string name = ProgramName(null);

        _jobs.LoadProgram(_program.Lines, name);

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Milling_LoadedFormat", "'{0}' is loaded into the job. Press Cycle Start on the main screen to run it."),
            name);

        _navigation?.ShowMainScreen();
    }

    // ── The numbers ─────────────────────────────────────

    /// <summary>The parameters the generator and the preview are given.</summary>
    private MillingParameters Parameters => new()
    {
        Width = Width,
        Height = Height,
        Diameter = Diameter,
        SlotLength = SlotLength,
        Depth = Depth,
        PeckDepth = PeckDepth,
        ToolDiameter = ToolDiameter,
        StepDown = StepDown,
        StepOverPercent = StepOverPercent,
        FeedRate = Feed,
        PlungeFeedRate = PlungeFeed,
        SafeZ = SafeZ,
        SpindleRpm = SpindleRpm,
    };

    /// <summary>The stock as the operator entered it, before it is recorded.</summary>
    private MillingStock EnteredStock => new()
    {
        Width = StockWidth,
        Height = StockHeight,
        Thickness = StockThickness,
    };

    /// <summary>The operation being edited, as it would join the job.</summary>
    private MillingOperationSpec Draft() => new()
    {
        Operation = Operation,
        Parameters = Parameters,
        Tool = _setup.Tool,
    };

    /// <summary>Writes a recommendation into the numbers and says it back.</summary>
    private void Apply(MillingAdvice advice)
    {
        _applying = true;

        try
        {
            StepDown = advice.StepDown;
            Feed = advice.FeedRate;
            PlungeFeed = advice.PlungeFeedRate;
            StepOverPercent = advice.StepOverPercent;
            PeckDepth = advice.PeckDepth;

            if (_setup.SpindleControl == MillingSpindleControl.Program)
                SpindleRpm = advice.SpindleRpm;
        }
        finally
        {
            _applying = false;
        }

        _advice = advice;
        AdviceText = _narrator.ReadBack(Draft(), _setup.Material, advice,
            _generator.Generate(Operation, advice.ApplyTo(Parameters, _setup.SpindleControl)),
            _setup.SpindleControl);

        Rebuild();
    }

    /// <summary>
    /// Takes the numbers the operator just set as the operation's own — a change made by hand retires the
    /// recommendation, because the sentence on screen no longer describes what would be cut.
    /// </summary>
    /// <remarks>
    /// A recall writes a dozen numbers at once through the same setters; while it does, the screen is
    /// assembling one answer and rebuilds once at the end rather than once per box
    /// (<see cref="EditOperation"/>).
    /// </remarks>
    private void Edited()
    {
        if (_loading)
            return;

        if (!_applying)
        {
            _advice = null;
            AdviceText = string.Empty;
        }

        Rebuild();
    }

    /// <summary>Puts the shape's starting sizes back on the drawing — a new operation starts somewhere.</summary>
    private void ApplyDefaults()
    {
        MillingParameters defaults = _setup.Defaults(Operation);

        _applying = true;

        try
        {
            Width = defaults.Width;
            Height = defaults.Height;
            Diameter = defaults.Diameter;
            SlotLength = defaults.SlotLength;
            Depth = defaults.Depth;
            SafeZ = defaults.SafeZ;
        }
        finally
        {
            _applying = false;
        }

        _advice = null;
        AdviceText = string.Empty;

        if (!_loading)
            Rebuild();
    }

    /// <summary>
    /// Rebuilds the program and both pictures from the numbers, and tells the view.
    /// </summary>
    /// <param name="touched">
    /// Whether what will be cut has changed. Opening or closing a row's editor changes no number, so it
    /// must not make a finished air run stale — the trace still belongs to this job.
    /// </param>
    private void Rebuild(bool touched = true)
    {
        MillingParameters parameters = Parameters;

        _preview = _previews.Build(Operation, parameters);
        _steps = BuildSteps(_preview);
        PlaceFields();

        _jobPreview = HasJob ? _previews.Build(_setup.Job) : MillingPreview.Invalid();
        _entries = BuildEntries();
        _draftProgram = _generator.Generate(Operation, parameters);
        _program = HasJob ? _generator.Generate(_setup.Job) : _draftProgram;

        // Every edit makes an earlier trace stale: it was a trace of a job that is no longer this one.
        if (touched)
            _edits++;

        RefreshGate();

        NotifyAll();
    }

    /// <summary>Names each step of the cut, in the operator's language.</summary>
    private IReadOnlyList<MillingStep> BuildSteps(MillingPreview preview)
    {
        var steps = new List<MillingStep>(preview.Stages.Count);

        foreach (MillingStage stage in preview.Stages)
            steps.Add(new MillingStep(steps.Count, Caption(stage)));

        return steps;
    }

    /// <summary>What one step is called: the block it starts from, or the level it cuts to.</summary>
    private string Caption(MillingStage stage)
    {
        string template = stage.Kind switch
        {
            MillingStageKind.Stock => Text("Milling_StepStock", "Block"),
            MillingStageKind.Roughing => Text("Milling_StepRoughing", "Rough Z-{0} mm"),
            MillingStageKind.Finishing => Text("Milling_StepFinishing", "Finish Z-{0} mm"),
            MillingStageKind.Slotting => Text("Milling_StepSlotting", "Slot Z-{0} mm"),
            MillingStageKind.Contouring => Text("Milling_StepContouring", "Contour Z-{0} mm"),
            _ => Text("Milling_StepDrilling", "Drill Z-{0} mm"),
        };

        return stage.Depth is double depth
            ? string.Format(CultureInfo.CurrentCulture, template,
                depth.ToString("0.###", CultureInfo.InvariantCulture))
            : template;
    }

    /// <summary>The operations in the job, one row each: what it is, what cuts it, how deep.</summary>
    private IReadOnlyList<MillingJobEntry> BuildEntries()
    {
        var entries = new List<MillingJobEntry>(_setup.Job.Operations.Count);

        foreach (MillingOperationSpec spec in _setup.Job.Operations)
        {
            entries.Add(new MillingJobEntry
            {
                Index = entries.Count,
                IsEditing = entries.Count == _editingIndex,
                IsInlineEditing = entries.Count == _inlineIndex,
                CanMoveUp = entries.Count > 0,
                CanMoveDown = entries.Count < _setup.Job.Operations.Count - 1,
                Text = string.Format(CultureInfo.CurrentCulture,
                    Text("Milling_JobEntryFormat", "{0} · {1} mm {2} · {3}"),
                    OperationNameOf(spec.Operation),
                    spec.Tool.Diameter.ToString("0.###", CultureInfo.CurrentCulture),
                    ToolKindName(spec.Tool.Kind),
                    string.Format(CultureInfo.CurrentCulture,
                        Text("Milling_EntryDepth", "depth {0} mm"),
                        spec.Parameters.Depth.ToString("0.###", CultureInfo.CurrentCulture))),
            });
        }

        return entries;
    }

    /// <summary>
    /// The boxes, each wrapping the parameter it edits. Built once: the screen keeps them, so a box the
    /// operator is typing in survives the operation being changed and the drawing being rebuilt.
    /// </summary>
    private List<MillingFieldViewModel> BuildFields() =>
    [
        new(MillingField.Width, () => Text("Milling_FldWidth", "Width"),
            () => Width, value => Width = value),
        new(MillingField.Height, () => Text("Milling_FldHeight", "Height"),
            () => Height, value => Height = value),
        new(MillingField.Diameter, () => Text("Milling_FldDiameter", "Diameter"),
            () => Diameter, value => Diameter = value),
        new(MillingField.SlotLength, () => Text("Milling_FldSlot", "Length"),
            () => SlotLength, value => SlotLength = value),
        new(MillingField.Depth, () => Text("Milling_FldDepth", "Depth"),
            () => Depth, value => Depth = value),
    ];

    /// <summary>
    /// Tells each box where its dimension line is in the picture just rebuilt. An operation that draws no
    /// dimension for a parameter takes its box off the drawing rather than leaving it where the last
    /// operation put it.
    /// </summary>
    private void PlaceFields()
    {
        foreach (MillingFieldViewModel field in _fields)
        {
            MillingDimension? dimension = _preview.Dimensions.FirstOrDefault(d => d.Field == field.Field);

            if (dimension is null)
                field.Unplace();
            else
                field.Place(dimension);
        }
    }

    // ── The machine, the picture and the words ──────────

    /// <summary>The setup and the machine at this moment — what the safety checks read.</summary>
    private MillingSafetyContext Context() => new()
    {
        Job = _setup.Job,
        Travel = _machine.Travel,
        Origin = _machine.Origin,
        WorkZero = _machine.WorkZero,
        Current = _machine.Current,
        AirRunDone = AirRunDone,
        SpindleOn = SpindleConfirmed,
        MountedTool = _setup.Tool,
    };

    /// <summary>The run ended: a finished trace counts for the job as it was, a stopped one does not.</summary>
    private void Ended()
    {
        _airRunAt = _run.LastRunCompleted ? _edits : -1;
        RefreshGate();

        OnPropertyChanged(nameof(AirRunDone));
        NotifyRun();
    }

    /// <summary>The run changed: the state, the progress and everything that depends on them.</summary>
    private void NotifyRun()
    {
        OnPropertyChanged(nameof(RunState));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(CanStartAirRun));
        OnPropertyChanged(nameof(CanLoad));

        StartAirRunCommand.NotifyCanExecuteChanged();
        LoadIntoJobCommand.NotifyCanExecuteChanged();
        AddOperationCommand.NotifyCanExecuteChanged();
        RepeatOperationCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Everything the panels read from the numbers is told, after a rebuild.</summary>
    private void NotifyAll()
    {
        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(JobPreview));
        OnPropertyChanged(nameof(HasJob));
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(PlanText));
        OnPropertyChanged(nameof(Steps));
        OnPropertyChanged(nameof(LastStepIndex));
        OnPropertyChanged(nameof(Program));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(HasAdvice));
        OnPropertyChanged(nameof(AirRunDone));
        OnPropertyChanged(nameof(SafetyIssues));
        OnPropertyChanged(nameof(CanAddOperation));
        OnPropertyChanged(nameof(CanStartAirRun));
        OnPropertyChanged(nameof(CanLoad));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(EditingText));
        OnPropertyChanged(nameof(IsInlineEditing));
        OnPropertyChanged(nameof(CanApplyInline));

        SlowerCommand.NotifyCanExecuteChanged();
        AddOperationCommand.NotifyCanExecuteChanged();
        RepeatOperationCommand.NotifyCanExecuteChanged();
        ClearJobCommand.NotifyCanExecuteChanged();
        StartAirRunCommand.NotifyCanExecuteChanged();
        LoadIntoJobCommand.NotifyCanExecuteChanged();
        CancelEditCommand.NotifyCanExecuteChanged();
        ApplyInlineCommand.NotifyCanExecuteChanged();
    }

    // ── Keeping the setup in step ───────────────────────

    partial void OnOperationChanged(MillingOperation value)
    {
        OnPropertyChanged(nameof(IsFace));
        OnPropertyChanged(nameof(IsRectangularPocket));
        OnPropertyChanged(nameof(IsCircularPocket));
        OnPropertyChanged(nameof(IsSlot));
        OnPropertyChanged(nameof(IsContour));
        OnPropertyChanged(nameof(IsDrill));
        OnPropertyChanged(nameof(NeedsStepOver));
        OnPropertyChanged(nameof(NeedsPeck));
        OnPropertyChanged(nameof(OperationName));

        ApplyDefaults();
    }

    partial void OnToolKindChanged(MillingToolKind value)
    {
        OnPropertyChanged(nameof(IsEndMill));
        OnPropertyChanged(nameof(IsVBit));
        OnPropertyChanged(nameof(IsDrillTool));

        _setup.SetTool(_setup.Tool with { Kind = value });
        Edited();
    }

    partial void OnToolDiameterChanged(double value)
    {
        _setup.SetTool(_setup.Tool with { Diameter = value });
        Edited();
    }

    partial void OnMaterialChanged(MillingMaterial value)
    {
        OnPropertyChanged(nameof(IsAluminium));
        OnPropertyChanged(nameof(IsWood));
        OnPropertyChanged(nameof(IsMdf));
        OnPropertyChanged(nameof(IsAcrylic));
        OnPropertyChanged(nameof(IsBrass));

        _setup.SetMaterial(value);
        Edited();
    }

    partial void OnStockWidthChanged(double value) => ApplyStock();
    partial void OnStockHeightChanged(double value) => ApplyStock();
    partial void OnStockThicknessChanged(double value) => ApplyStock();
    partial void OnWidthChanged(double value) => Edited();
    partial void OnHeightChanged(double value) => Edited();
    partial void OnDiameterChanged(double value) => Edited();
    partial void OnSlotLengthChanged(double value) => Edited();
    partial void OnDepthChanged(double value) => Edited();
    partial void OnPeckDepthChanged(double value) => Edited();
    partial void OnStepDownChanged(double value) => Edited();
    partial void OnStepOverPercentChanged(double value) => Edited();
    partial void OnFeedChanged(double value) => Edited();
    partial void OnPlungeFeedChanged(double value) => Edited();
    partial void OnSafeZChanged(double value) => Edited();
    partial void OnSpindleRpmChanged(double value) => Edited();
    partial void OnSpindleConfirmedChanged(bool value) => RefreshGate();

    // A row's own numbers are taken in by its "apply" button, so that button has to know whether what
    // was typed is a number a cut can be made from — no rebuild, the job has not changed yet.
    partial void OnInlineDepthChanged(double value) => NotifyInline();
    partial void OnInlineStepDownChanged(double value) => NotifyInline();
    partial void OnInlineFeedChanged(double value) => NotifyInline();

    private void NotifyInline()
    {
        OnPropertyChanged(nameof(CanApplyInline));
        ApplyInlineCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Re-reads the gate for the next move: what blocks the air run while it has not been made, and what
    /// blocks the load once it has. The spindle confirmation neither changes what will be cut nor makes an
    /// air run stale — it only clears the load, so it re-reads rather than rebuilding.
    /// </summary>
    private void RefreshGate()
    {
        _issues = !HasJob
            ? []
            : _run.Explain(AirRunDone ? MillingSafetyPhase.Cut : MillingSafetyPhase.AirRun);

        OnPropertyChanged(nameof(SafetyIssues));
        OnPropertyChanged(nameof(SafetyClear));
        OnPropertyChanged(nameof(CanLoad));
        LoadIntoJobCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Records the stock the operator measured, or says why it was not taken.</summary>
    private void ApplyStock()
    {
        if (!_setup.SetStock(EnteredStock))
        {
            Status = Text("Milling_StockInvalid", "The width, height and thickness have to be greater than zero.");
            return;
        }

        // The shape's starting sizes are the stock's own, so a new block means new starting sizes.
        ApplyDefaults();
    }

    // ── Names ───────────────────────────────────────────

    /// <summary>The operation's own name, in the operator's language.</summary>
    public string OperationName => OperationNameOf(Operation);

    /// <summary>
    /// The loaded program's name: which wizard made it, and out of which operations. It travels as the
    /// job's program name, so the job bar says "밀링 마법사 · 면치기 → 사각 포켓" rather than nothing.
    /// </summary>
    private string ProgramName(string? what)
    {
        string operations = HasJob
            ? string.Join(" → ", _setup.Job.Operations.Select(spec => OperationNameOf(spec.Operation)))
            : OperationName;

        string wizard = Text("Menu_MillingWizards", "Milling");

        return what is null ? $"{wizard} · {operations}" : $"{wizard} · {what}";
    }

    private string OperationNameOf(MillingOperation operation) => operation switch
    {
        MillingOperation.Face => Text("Milling_OpFace", "Facing"),
        MillingOperation.RectangularPocket => Text("Milling_OpRectPocket", "Rectangular pocket"),
        MillingOperation.CircularPocket => Text("Milling_OpCircularPocket", "Round pocket"),
        MillingOperation.Slot => Text("Milling_OpSlot", "Slot"),
        MillingOperation.Contour => Text("Milling_OpContour", "Contour"),
        _ => Text("Milling_OpDrill", "Drill"),
    };

    private string ToolKindName(MillingToolKind kind) => kind switch
    {
        MillingToolKind.EndMill => Text("Milling_ToolKindEndMill", "end mill"),
        MillingToolKind.VBit => Text("Milling_ToolKindVBit", "V-bit"),
        _ => Text("Milling_ToolKindDrill", "drill"),
    };

    /// <summary>
    /// A UI string in the operator's language. The screen's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — and fall back to
    /// English where no UI framework registered a service (unit tests, headless composition).
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;

    /// <summary>Who starts the spindle: the operator unless the settings say the program may.</summary>
    private static MillingSpindleControl SpindleControl(IAppConfigService? config)
    {
        string policy = config?.GetString("Milling", "SpindleControl", nameof(MillingSpindleControl.Manual))
                        ?? nameof(MillingSpindleControl.Manual);

        return Enum.TryParse(policy, ignoreCase: true, out MillingSpindleControl parsed)
            ? parsed
            : MillingSpindleControl.Manual;
    }
}
