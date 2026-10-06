/*
 * MillingViewModel.cs - part of ioSender UI library
 *
 * The milling wizard: the parameters of one operation, the picture and the program they add up to, and
 * the button that hands that program to the job.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;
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
/// The milling wizard — a small CAM: an operation, the numbers to cut it with, the picture and the GCode
/// they add up to, and one action that puts that GCode into the job.
/// </summary>
/// <remarks>
/// <para>
/// Both the picture and the program are rebuilt as the operator changes a number, because the wizard's
/// promise is that what is on screen <em>is</em> what will run. The generator and the preview builder are
/// both pure and share one pass and level schedule (<see cref="MillingGeometry"/>), so the two cannot
/// disagree.
/// </para>
/// <para>
/// The wizard does not stream anything itself. Loading the program into <see cref="IJobRunner"/> makes it
/// the app's loaded program: the listing and the toolpath show it, the progress follows it, and the main
/// screen's cycle start runs it. The wizard then asks the shell for the main screen
/// (<see cref="IShellNavigation"/>), so the operator lands where the program is run.
/// </para>
/// </remarks>
public partial class MillingViewModel : ObservableObject
{
    private readonly IMillingProgramGenerator _generator;
    private readonly IMillingPreviewBuilder _previewBuilder;
    private readonly IJobRunner _jobs;
    private readonly ILocalizationService? _localization;
    private readonly IShellNavigation? _navigation;

    /// <summary>
    /// The boxes the drawing carries, one per size it can edit. Built once: each box wraps the parameter
    /// it edits, so the drawing only has to say where the dimension for it stands.
    /// </summary>
    private readonly List<MillingFieldViewModel> _fields;

    /// <summary>The program the current parameters generate, shared by the read-out and the load.</summary>
    private MillingProgram _program = MillingProgram.Invalid(MillingError.InvalidDimensions);

    /// <summary>The picture of the cut, built from the same parameters as the program.</summary>
    private MillingPreview _preview = MillingPreview.Invalid();

    /// <summary>The steps of the cut, named for the operator.</summary>
    private IReadOnlyList<MillingStep> _steps = [];

    /// <summary>
    /// Builds the wizard. The generator and the preview builder come from Core (both are pure), the job
    /// runner is what the generated program is handed to — the one thing in the app that streams lines to
    /// a controller — and the navigation is how the wizard asks the shell for the main screen.
    /// </summary>
    public MillingViewModel(IMillingProgramGenerator generator, IMillingPreviewBuilder previewBuilder,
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

    /// <summary>
    /// The operation's own name, for the program's title — what the job bar shows once it is loaded.
    /// </summary>
    public string OperationName => Operation switch
    {
        MillingOperation.Face => Text("Milling_OpFace", "Facing"),
        MillingOperation.RectangularPocket => Text("Milling_OpRectPocket", "Rectangular pocket"),
        MillingOperation.CircularPocket => Text("Milling_OpCircularPocket", "Round pocket"),
        MillingOperation.Slot => Text("Milling_OpSlot", "Slot"),
        MillingOperation.Contour => Text("Milling_OpContour", "Contour"),
        _ => Text("Milling_OpDrill", "Drill"),
    };

    // ── The numbers to cut with (millimetres) ───────────

    /// <summary>Diameter of the cutter in the spindle.</summary>
    [ObservableProperty]
    private double _toolDiameter = 6;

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
    private double _spindleRpm = 1000;

    // ── What the parameters add up to ───────────────────

    /// <summary>
    /// The picture of the cut: the block from above with the toolpaths on it, and the same block from the
    /// front with the cut in it. The view draws it rather than the ViewModel turning it into pixels.
    /// </summary>
    public MillingPreview Preview => _preview;

    /// <summary>
    /// The steps of the cut as the operator reads them — the manual the drawing column lists beside the
    /// drawing. Each step carries its own place in the sequence, so the drawing control can look it up.
    /// </summary>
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

    /// <summary>What the program will do, in one line: how long it is, how deep it goes.</summary>
    public string Summary => _program.IsValid
        ? string.Format(CultureInfo.CurrentCulture,
            Text("Milling_SummaryFormat", "{0} lines · {1} depth levels · down to {2} mm"),
            _program.Lines.Count, _program.Passes,
            _program.Depth.ToString("0.###", CultureInfo.InvariantCulture))
        : string.Empty;

    /// <summary>Why there is no program, or empty while there is one.</summary>
    public string Error => _program.Error switch
    {
        MillingError.InvalidDimensions =>
            Text("Milling_InvalidDimensions", "Every dimension, feed and step has to be greater than zero."),

        MillingError.ToolDoesNotFit =>
            Text("Milling_ToolDoesNotFit", "The tool is wider than the pocket: nothing could be cleared."),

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
    /// Loading rather than running: the machine must not start cutting because a number was changed and a
    /// button pressed on this screen. The operator still starts the run from the one cycle-start control
    /// the shell has, after seeing the program in the listing — which is the screen this hands them to.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private void LoadIntoJob()
    {
        string name = ProgramName;

        _jobs.LoadProgram(_program.Lines, name);

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Milling_LoadedFormat", "'{0}' is loaded into the job. Press Cycle Start on the main screen to run it."),
            name);

        _navigation?.ShowMainScreen();
    }

    /// <summary>
    /// What the loaded program is called: which wizard made it, and out of which operation. It travels as
    /// the job's program name, so the job bar says "밀링 마법사 · 면치기" rather than nothing.
    /// </summary>
    private string ProgramName =>
        $"{Text("Menu_MillingWizards", "Milling wizard")} · {OperationName}";

    // ── Regenerating ────────────────────────────────────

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
        Rebuild();
    }

    partial void OnToolDiameterChanged(double value) => Rebuild();
    partial void OnWidthChanged(double value) => Rebuild();
    partial void OnHeightChanged(double value) => Rebuild();
    partial void OnDiameterChanged(double value) => Rebuild();
    partial void OnSlotLengthChanged(double value) => Rebuild();
    partial void OnDepthChanged(double value) => Rebuild();
    partial void OnPeckDepthChanged(double value) => Rebuild();
    partial void OnStepDownChanged(double value) => Rebuild();
    partial void OnStepOverPercentChanged(double value) => Rebuild();
    partial void OnFeedChanged(double value) => Rebuild();
    partial void OnPlungeFeedChanged(double value) => Rebuild();
    partial void OnSafeZChanged(double value) => Rebuild();
    partial void OnSpindleRpmChanged(double value) => Rebuild();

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

    /// <summary>
    /// The boxes, each wrapping the parameter it edits. Built once: the wizard keeps them, so a box the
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

    /// <summary>
    /// A UI string in the operator's language. The wizard's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — and fall back to
    /// English where no UI framework registered a service (unit tests, headless composition).
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
