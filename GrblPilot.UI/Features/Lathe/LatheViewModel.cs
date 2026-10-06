/*
 * LatheViewModel.cs - part of ioSender UI library
 *
 * The lathe wizard: the parameters of one operation, the picture and the program they add up to, and
 * the button that hands that program to the job.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// One step of the preview's manual: where it sits in the sequence, and what to call it.
/// </summary>
/// <remarks>
/// The index is the step's own place in <see cref="LathePreview.Stages"/>, which is what the drawing
/// control needs to know which step to draw — the caption is only for the operator.
/// </remarks>
public sealed record LatheStep(int Index, string Caption)
{
    /// <summary>The step's number as the operator counts them, from one.</summary>
    public int Number => Index + 1;
}

/// <summary>
/// The lathe wizard — a small CAM: an operation, the numbers to cut it with, the picture and the GCode
/// they add up to, and one action that puts that GCode into the job.
/// </summary>
/// <remarks>
/// <para>
/// Both the picture and the program are rebuilt as the operator changes a number, because the wizard's
/// promise is that what is on screen <em>is</em> what will run; there is no separate "calculate" step
/// to forget. The generator and the preview builder are both pure and share one pass schedule
/// (<see cref="LatheGeometry"/>), so regenerating on every keystroke costs a few hundred computations
/// and the two cannot disagree.
/// </para>
/// <para>
/// The wizard does not stream anything itself. Loading the program into <see cref="IJobRunner"/> makes
/// it the app's loaded program: the listing and the toolpath show it, the progress follows it, and the
/// main screen's cycle start runs it under the sender's flow control. The wizard then asks the shell
/// for the main screen (<see cref="IShellNavigation"/>), so the operator lands where the program is run
/// rather than wondering where it went.
/// </para>
/// <para>
/// Only the numbers the chosen operation reads are on screen; the rest are collapsed rather than greyed
/// out, so the page says what it is about to cut instead of offering settings that would do nothing.
/// </para>
/// </remarks>
public partial class LatheViewModel : ObservableObject
{
    private readonly ILatheProgramGenerator _generator;
    private readonly ILathePreviewBuilder _previewBuilder;
    private readonly IJobRunner _jobs;
    private readonly ILocalizationService? _localization;
    private readonly IShellNavigation? _navigation;

    /// <summary>
    /// The boxes the drawing carries, one per size it can edit. Built once: each box wraps the
    /// parameter it edits, so the drawing only has to say where the dimension for it stands.
    /// </summary>
    private readonly List<LatheFieldViewModel> _fields;

    /// <summary>The program the current parameters generate, shared by the read-out and the load.</summary>
    private LatheProgram _program = LatheProgram.Invalid(LatheError.InvalidDimensions);

    /// <summary>The picture of the cut, built from the same parameters as the program.</summary>
    private LathePreview _preview = LathePreview.Invalid(0);

    /// <summary>The steps of the cut, named for the operator.</summary>
    private IReadOnlyList<LatheStep> _steps = [];

    /// <summary>
    /// Builds the wizard. The generator and the preview builder come from Core (both are pure), the job
    /// runner is what the generated program is handed to — the one thing in the app that streams lines
    /// to a controller — and the navigation is how the wizard asks the shell for the main screen.
    /// </summary>
    public LatheViewModel(ILatheProgramGenerator generator, ILathePreviewBuilder previewBuilder,
                          IJobRunner jobs, ILocalizationService? localization = null,
                          IShellNavigation? navigation = null)
    {
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _previewBuilder = previewBuilder ?? throw new ArgumentNullException(nameof(previewBuilder));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        _localization = localization;
        _navigation = navigation;
        _fields = BuildFields();

        Rebuild();
    }

    // ── The operation ───────────────────────────────────

    /// <summary>The cut to make. Facing by default: it is what a bar starts with.</summary>
    [ObservableProperty]
    private LatheOperation _operation = LatheOperation.Facing;

    /// <summary>Whether the chosen operation is a facing pass.</summary>
    public bool IsFacing => Operation == LatheOperation.Facing;

    /// <summary>Whether the chosen operation turns an outside diameter.</summary>
    public bool IsTurning => Operation == LatheOperation.Turning;

    /// <summary>Whether the chosen operation leaves a shoulder standing.</summary>
    public bool IsProfiling => Operation == LatheOperation.Profiling;

    /// <summary>Whether the chosen operation cuts a groove (or parts the work off).</summary>
    public bool IsGrooving => Operation == LatheOperation.Grooving;

    /// <summary>Whether the chosen operation opens a bore.</summary>
    public bool IsBoring => Operation == LatheOperation.Boring;

    /// <summary>Whether the chosen operation cuts a thread.</summary>
    public bool IsThreading => Operation == LatheOperation.Threading;

    /// <summary>Choose the operation; the view's buttons carry one each.</summary>
    [RelayCommand]
    private void SelectOperation(string? operation)
    {
        if (Enum.TryParse(operation, out LatheOperation parsed) && Enum.IsDefined(parsed))
            Operation = parsed;
    }

    /// <summary>
    /// The operation's own name, for the program's title — what the job bar shows once it is loaded.
    /// </summary>
    public string OperationName => Operation switch
    {
        LatheOperation.Facing => Text("Lathe_OpFacing", "Facing"),
        LatheOperation.Turning => Text("Lathe_OpTurning", "Turning"),
        LatheOperation.Profiling => Text("Lathe_OpProfiling", "Shoulder"),
        LatheOperation.Grooving => Text("Lathe_OpGrooving", "Grooving"),
        LatheOperation.Boring => Text("Lathe_OpBoring", "Boring"),
        _ => Text("Lathe_OpThreading", "Threading"),
    };

    // ── Which numbers the operation reads ───────────────

    /// <summary>Whether the operation has an outside diameter to clear.</summary>
    public bool NeedsStockDiameter => !IsBoring && !IsThreading;

    /// <summary>Whether the operation names the size at the near end (turning) or the existing bore (boring).</summary>
    public bool NeedsStartDiameter => IsTurning || IsBoring;

    /// <summary>Whether the operation names the size at the far end — which is what makes it a taper.</summary>
    public bool NeedsEndDiameter => IsTurning;

    /// <summary>Whether one target diameter stands for the size the cut aims at.</summary>
    public bool NeedsTargetDiameter => IsProfiling || IsGrooving || IsBoring || IsThreading;

    /// <summary>Whether the operation reaches along Z.</summary>
    public bool NeedsLength => !IsFacing;

    /// <summary>Whether the operation takes material off the face instead.</summary>
    public bool NeedsDepth => IsFacing;

    /// <summary>Whether the operation cuts a groove.</summary>
    public bool NeedsGrooveWidth => IsGrooving;

    /// <summary>Whether the operation steps down a radius at a time.</summary>
    public bool NeedsStepDown => IsTurning || IsProfiling || IsBoring;

    /// <summary>Whether the operation cuts a thread, so its pitch and passes are asked for.</summary>
    public bool NeedsThread => IsThreading;

    // ── The numbers to cut with (millimetres) ───────────

    /// <summary>Outside diameter of the stock as it is set up.</summary>
    [ObservableProperty]
    private double _stockDiameter = 40;

    /// <summary>Diameter at the near end of the cut (turning), or the bore that is already there (boring).</summary>
    [ObservableProperty]
    private double _startDiameter = 20;

    /// <summary>Diameter at the far end of the cut — different from the start makes a taper.</summary>
    [ObservableProperty]
    private double _endDiameter = 20;

    /// <summary>The groove's core (0 parts off), the finished bore, or a thread's nominal size.</summary>
    [ObservableProperty]
    private double _targetDiameter = 30;

    /// <summary>How far the cut reaches along Z.</summary>
    [ObservableProperty]
    private double _length = 20;

    /// <summary>How much to take off the end face.</summary>
    [ObservableProperty]
    private double _depth = 1;

    /// <summary>Width of the grooving tool.</summary>
    [ObservableProperty]
    private double _toolWidth = 3;

    /// <summary>How wide the groove is.</summary>
    [ObservableProperty]
    private double _grooveWidth = 3;

    /// <summary>Thread pitch in millimetres.</summary>
    [ObservableProperty]
    private double _pitch = 1.5;

    /// <summary>How many passes to cut the thread in.</summary>
    [ObservableProperty]
    private int _threadPasses = 4;

    /// <summary>How much radius one pass takes off.</summary>
    [ObservableProperty]
    private double _stepDown = 1;

    /// <summary>Cutting feed, in millimetres per minute.</summary>
    [ObservableProperty]
    private double _feed = 200;

    /// <summary>Feed used while entering the material, in millimetres per minute.</summary>
    [ObservableProperty]
    private double _plungeFeed = 50;

    /// <summary>How far the tool clears the work, in millimetres.</summary>
    [ObservableProperty]
    private double _clearance = 2;

    // ── The spindle ─────────────────────────────────────

    /// <summary>Whether the spindle holds one speed or follows the surface speed.</summary>
    [ObservableProperty]
    private SpindleSpeedMode _spindleMode = SpindleSpeedMode.FixedSpeed;

    /// <summary>Whether the spindle holds one speed (rpm).</summary>
    public bool IsFixedSpeed => SpindleMode == SpindleSpeedMode.FixedSpeed;

    /// <summary>Whether the spindle follows the surface speed (m/min).</summary>
    public bool IsConstantSurface => SpindleMode == SpindleSpeedMode.ConstantSurface;

    /// <summary>Speed the spindle holds, in rpm. Zero leaves the spindle alone.</summary>
    [ObservableProperty]
    private double _spindleRpm = 800;

    /// <summary>Cutting speed the spindle follows, in metres per minute.</summary>
    [ObservableProperty]
    private double _surfaceSpeed = 120;

    /// <summary>Ceiling for the speed the surface speed asks for, in rpm.</summary>
    [ObservableProperty]
    private double _maxRpm = 2000;

    /// <summary>Choose the spindle speed mode; the view's radios carry one each.</summary>
    [RelayCommand]
    private void SelectSpindleMode(string? mode)
    {
        if (Enum.TryParse(mode, out SpindleSpeedMode parsed) && Enum.IsDefined(parsed))
            SpindleMode = parsed;
    }

    // ── Threading ───────────────────────────────────────

    /// <summary>Which block the threading program is written with.</summary>
    [ObservableProperty]
    private ThreadMethod _threadMethod = ThreadMethod.CannedCycle;

    /// <summary>Whether threading is written as one canned cycle.</summary>
    public bool IsCannedThread => ThreadMethod == ThreadMethod.CannedCycle;

    /// <summary>Whether threading is written as one synchronised pass per block.</summary>
    public bool IsRepeatedThread => ThreadMethod == ThreadMethod.RepeatedPasses;

    /// <summary>Choose how the thread is written; the view's radios carry one each.</summary>
    [RelayCommand]
    private void SelectThreadMethod(string? method)
    {
        if (Enum.TryParse(method, out ThreadMethod parsed) && Enum.IsDefined(parsed))
            ThreadMethod = parsed;
    }

    // ── What the parameters add up to ───────────────────

    /// <summary>
    /// The picture of the cut: the material drawn as it comes down, one step at a time. The view draws
    /// it rather than the ViewModel turning it into pixels, so nothing here knows about a canvas.
    /// </summary>
    public LathePreview Preview => _preview;

    /// <summary>
    /// The steps of the cut as the operator reads them — the manual the preview column lists beside the
    /// drawing. Each step carries its own place in the sequence, so the drawing control can look the
    /// step up.
    /// </summary>
    public IReadOnlyList<LatheStep> Steps => _steps;

    /// <summary>The step the finished part is drawn in, for the large view.</summary>
    public int LastStepIndex => _preview.LastStageIndex;

    /// <summary>
    /// The boxes the drawing carries: one per size the operator can change, placed on the dimension line
    /// the preview drew for it. A size this operation has no dimension for is simply not shown, so the
    /// drawing only ever offers what it is about to cut.
    /// </summary>
    public IReadOnlyList<LatheFieldViewModel> DimensionFields => _fields;

    /// <summary>
    /// The boxes, each wrapping the parameter it edits. Built once: the wizard keeps them, so a box the
    /// operator is typing in survives the operation being changed and the drawing being rebuilt.
    /// </summary>
    private List<LatheFieldViewModel> BuildFields() =>
    [
        new(LatheField.StockDiameter, () => Text("Lathe_FldStock", "Stock"),
            () => StockDiameter, value => StockDiameter = value),
        new(LatheField.StartDiameter, () => Text("Lathe_FldStart", "Start"),
            () => StartDiameter, value => StartDiameter = value),
        new(LatheField.EndDiameter, () => Text("Lathe_FldEnd", "End"),
            () => EndDiameter, value => EndDiameter = value),
        new(LatheField.TargetDiameter, () => Text("Lathe_FldTarget", "Target"),
            () => TargetDiameter, value => TargetDiameter = value),
        new(LatheField.Length, () => Text("Lathe_FldLength", "Length"),
            () => Length, value => Length = value),
        new(LatheField.Depth, () => Text("Lathe_FldDepth", "Depth"),
            () => Depth, value => Depth = value),
        new(LatheField.GrooveWidth, () => Text("Lathe_FldGroove", "Groove"),
            () => GrooveWidth, value => GrooveWidth = value),
    ];

    /// <summary>
    /// Tells each box where its dimension line is in the picture just rebuilt. An operation that draws
    /// no dimension for a parameter takes its box off the drawing rather than leaving it where the last
    /// operation put it.
    /// </summary>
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

    /// <summary>The generated program, one line per row — what the operator reviews before loading it.</summary>
    public string Program => _program.Lines.Count > 0
        ? string.Join(Environment.NewLine, _program.Lines)
        : Text("Lathe_PreviewEmpty", "Nothing to generate yet.");

    /// <summary>What the program will do, in one line: how long it is, how many passes, what it aims at.</summary>
    public string Summary
    {
        get
        {
            if (!_program.IsValid)
                return string.Empty;

            return _program.FinalDiameter > 0
                ? string.Format(CultureInfo.CurrentCulture,
                    Text("Lathe_SummaryDiameterFormat", "{0} lines · {1} passes · Ø{2} mm"),
                    _program.Lines.Count, _program.Passes,
                    _program.FinalDiameter.ToString("0.###", CultureInfo.InvariantCulture))
                : string.Format(CultureInfo.CurrentCulture,
                    Text("Lathe_SummaryFormat", "{0} lines · {1} passes"),
                    _program.Lines.Count, _program.Passes);
        }
    }

    /// <summary>Why there is no program, or empty while there is one.</summary>
    public string Error => _program.Error switch
    {
        LatheError.InvalidDimensions =>
            Text("Lathe_InvalidDimensions", "Every size, feed and step has to be greater than zero."),

        LatheError.NoMaterialToRemove =>
            Text("Lathe_NoMaterial", "The finished size is not inside the material: nothing would come off."),

        LatheError.ToolDoesNotFit =>
            Text("Lathe_ToolDoesNotFit", "The tool is wider than the groove: it would take the walls with it."),

        _ => string.Empty,
    };

    /// <summary>Whether there is a program to load; an invalid one would clear the job for nothing.</summary>
    public bool CanLoad => _program.IsValid;

    /// <summary>What the wizard last did — the note that tells the operator where the program went.</summary>
    [ObservableProperty]
    private string _status = string.Empty;

    // ── Loading it into the job ─────────────────────────

    /// <summary>
    /// Put the generated program into the job, where it becomes the loaded program: the listing and the
    /// toolpath show it and the main screen's cycle start runs it. The shell is then asked for that
    /// screen, so the operator is shown where the program is run.
    /// </summary>
    /// <remarks>
    /// Loading rather than running: the machine must not start cutting because a number was changed and
    /// a button pressed on this screen. The operator still starts the run from the one cycle-start
    /// control the shell has, after seeing the program in the listing — which is the screen this hands
    /// them to.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private void LoadIntoJob()
    {
        string name = ProgramName;

        _jobs.LoadProgram(_program.Lines, name);

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_LoadedFormat", "'{0}' is loaded into the job. Press Cycle Start on the main screen to run it."),
            name);

        // The program is where the main screen runs it, so take the operator there rather than leaving
        // them on the wizard wondering where it went. The shell owns which screen that is.
        _navigation?.ShowMainScreen();
    }

    /// <summary>
    /// What the loaded program is called: which wizard made it, and out of which operation. It travels
    /// as the job's program name, so the job bar says "선반 마법사 · 나사" rather than nothing.
    /// </summary>
    private string ProgramName =>
        $"{Text("Menu_LatheWizards", "Lathe wizard")} · {OperationName}";

    // ── Regenerating ────────────────────────────────────

    partial void OnOperationChanged(LatheOperation value)
    {
        OnPropertyChanged(nameof(IsFacing));
        OnPropertyChanged(nameof(IsTurning));
        OnPropertyChanged(nameof(IsProfiling));
        OnPropertyChanged(nameof(IsGrooving));
        OnPropertyChanged(nameof(IsBoring));
        OnPropertyChanged(nameof(IsThreading));
        OnPropertyChanged(nameof(NeedsStockDiameter));
        OnPropertyChanged(nameof(NeedsStartDiameter));
        OnPropertyChanged(nameof(NeedsEndDiameter));
        OnPropertyChanged(nameof(NeedsTargetDiameter));
        OnPropertyChanged(nameof(NeedsLength));
        OnPropertyChanged(nameof(NeedsDepth));
        OnPropertyChanged(nameof(NeedsGrooveWidth));
        OnPropertyChanged(nameof(NeedsStepDown));
        OnPropertyChanged(nameof(NeedsThread));
        OnPropertyChanged(nameof(OperationName));
        Rebuild();
    }

    partial void OnSpindleModeChanged(SpindleSpeedMode value)
    {
        OnPropertyChanged(nameof(IsFixedSpeed));
        OnPropertyChanged(nameof(IsConstantSurface));
        Rebuild();
    }

    partial void OnThreadMethodChanged(ThreadMethod value)
    {
        OnPropertyChanged(nameof(IsCannedThread));
        OnPropertyChanged(nameof(IsRepeatedThread));
        Rebuild();
    }

    partial void OnStockDiameterChanged(double value) => Rebuild();
    partial void OnStartDiameterChanged(double value) => Rebuild();
    partial void OnEndDiameterChanged(double value) => Rebuild();
    partial void OnTargetDiameterChanged(double value) => Rebuild();
    partial void OnLengthChanged(double value) => Rebuild();
    partial void OnDepthChanged(double value) => Rebuild();
    partial void OnToolWidthChanged(double value) => Rebuild();
    partial void OnGrooveWidthChanged(double value) => Rebuild();
    partial void OnPitchChanged(double value) => Rebuild();
    partial void OnThreadPassesChanged(int value) => Rebuild();
    partial void OnStepDownChanged(double value) => Rebuild();
    partial void OnFeedChanged(double value) => Rebuild();
    partial void OnPlungeFeedChanged(double value) => Rebuild();
    partial void OnClearanceChanged(double value) => Rebuild();
    partial void OnSpindleRpmChanged(double value) => Rebuild();
    partial void OnSurfaceSpeedChanged(double value) => Rebuild();
    partial void OnMaxRpmChanged(double value) => Rebuild();

    /// <summary>Rebuilds the program and the picture from the parameters, and tells the view.</summary>
    private void Rebuild()
    {
        _program = _generator.Generate(Operation, Parameters);
        _preview = _previewBuilder.Build(Operation, Parameters);
        _steps = BuildSteps(_preview);
        PlaceFields();
        Status = string.Empty;

        OnPropertyChanged(nameof(Program));
        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(Steps));
        OnPropertyChanged(nameof(LastStepIndex));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(CanLoad));
        LoadIntoJobCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Names each step of the cut, in the operator's language.</summary>
    private IReadOnlyList<LatheStep> BuildSteps(LathePreview preview)
    {
        var steps = new List<LatheStep>(preview.Stages.Count);

        foreach (LathePreviewStage stage in preview.Stages)
            steps.Add(new LatheStep(steps.Count, Caption(stage)));

        return steps;
    }

    /// <summary>
    /// What one step is called: the stock it starts from, or the cut it makes and the size it reaches.
    /// The wording follows the step's own kind, which the builder sets from the operation.
    /// </summary>
    private string Caption(LathePreviewStage stage)
    {
        string template = stage.Kind switch
        {
            LatheStageKind.Stock => Text("Lathe_StepStock", "Stock Ø{0}"),
            LatheStageKind.Facing => Text("Lathe_StepFacing", "Face to {0} mm"),
            LatheStageKind.Roughing => Text("Lathe_StepRoughing", "Rough to Ø{0}"),
            LatheStageKind.Finishing => Text("Lathe_StepFinishing", "Finish"),
            LatheStageKind.Grooving => Text("Lathe_StepGrooving", "Groove at {0} mm"),
            LatheStageKind.Parting => Text("Lathe_StepParting", "Part off"),
            LatheStageKind.Boring => Text("Lathe_StepBoring", "Bore to Ø{0}"),
            LatheStageKind.Threading => Text("Lathe_StepThreading", "Thread infeed {0} mm"),
            _ => string.Empty,
        };

        // The number the wording names: the size a roughing step came down to, the depth a facing or
        // grooving step reached, the infeed a threading pass took.
        double? number = stage.Kind switch
        {
            LatheStageKind.Stock => stage.KeyDiameter,
            LatheStageKind.Facing => stage.KeyZ,
            LatheStageKind.Roughing => stage.KeyDiameter,
            LatheStageKind.Grooving => stage.KeyZ,
            LatheStageKind.Boring => stage.KeyDiameter,
            LatheStageKind.Threading => stage.KeyZ,
            _ => null,
        };

        return number is double value
            ? string.Format(CultureInfo.CurrentCulture, template,
                value.ToString("0.###", CultureInfo.InvariantCulture))
            : template;
    }

    /// <summary>The parameters the generator and the preview are given.</summary>
    private LatheParameters Parameters => new()
    {
        StockDiameter = StockDiameter,
        StartDiameter = StartDiameter,
        EndDiameter = EndDiameter,
        TargetDiameter = TargetDiameter,
        Length = Length,
        Depth = Depth,
        ToolWidth = ToolWidth,
        GrooveWidth = GrooveWidth,
        Pitch = Pitch,
        ThreadPasses = ThreadPasses,
        StepDown = StepDown,
        FeedRate = Feed,
        PlungeFeedRate = PlungeFeed,
        Clearance = Clearance,
        SpindleMode = SpindleMode,
        SpindleRpm = SpindleRpm,
        SurfaceSpeed = SurfaceSpeed,
        MaxRpm = MaxRpm,
        ThreadMethod = ThreadMethod,
    };

    /// <summary>
    /// A UI string in the operator's language. The wizard's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — and fall back to
    /// English where no UI framework registered a service (unit tests, headless composition).
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
