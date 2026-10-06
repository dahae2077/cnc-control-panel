/*
 * MillingViewModel.cs - part of ioSender UI library
 *
 * The milling wizard: the parameters of one operation, the program they generate, and the button that
 * hands that program to the job.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The milling wizard — a small CAM: an operation, the numbers to cut it with, the GCode they add up
/// to, and one action that puts that GCode into the job.
/// </summary>
/// <remarks>
/// <para>
/// The program is regenerated as the operator changes a number, because the wizard's promise is that
/// what is on screen <em>is</em> what will run; there is no separate "calculate" step to forget. The
/// generator is pure, so regenerating on every keystroke costs a few hundred string formats.
/// </para>
/// <para>
/// The wizard does not stream anything itself. Loading the program into <see cref="IJobRunner"/> makes
/// it the app's loaded program: the listing and the toolpath show it, the progress follows it, and the
/// main screen's cycle start runs it under the sender's flow control. So a generated program is
/// reviewed and started exactly the way a file is, and there is one place in the app that sends a
/// program to the controller.
/// </para>
/// </remarks>
public partial class MillingViewModel : ObservableObject
{
    private readonly IMillingProgramGenerator _generator;
    private readonly IJobRunner _jobs;
    private readonly ILocalizationService? _localization;

    /// <summary>The program the current parameters generate, shared by the preview and the load.</summary>
    private MillingProgram _program = MillingProgram.Invalid(MillingError.InvalidDimensions);

    /// <summary>
    /// Builds the wizard. The generator comes from Core (it is pure), and the job runner is what the
    /// generated program is handed to — the one thing in the app that streams lines to a controller.
    /// </summary>
    public MillingViewModel(IMillingProgramGenerator generator, IJobRunner jobs,
                            ILocalizationService? localization = null)
    {
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        _localization = localization;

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

    /// <summary>
    /// Whether the operation works on a rectangular area, so the view shows the width and height
    /// fields and hides the hole's diameter. A round pocket measures itself with the diameter alone.
    /// </summary>
    public bool IsRectangular => !IsCircularPocket;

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
        _ => Text("Milling_OpCircularPocket", "Round pocket"),
    };

    // ── The numbers to cut with (millimetres) ───────────

    /// <summary>Diameter of the cutter in the spindle.</summary>
    [ObservableProperty]
    private double _toolDiameter = 6;

    /// <summary>Width of the area along X (facing, rectangular pocket).</summary>
    [ObservableProperty]
    private double _width = 100;

    /// <summary>Height of the area along Y (facing, rectangular pocket).</summary>
    [ObservableProperty]
    private double _height = 50;

    /// <summary>Diameter of the hole (round pocket).</summary>
    [ObservableProperty]
    private double _diameter = 20;

    /// <summary>How deep to cut below the stock's top.</summary>
    [ObservableProperty]
    private double _depth = 2;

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

    /// <summary>The generated program, one line per row — what the operator reviews before loading it.</summary>
    public string Preview => _program.Lines.Count > 0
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
    /// toolpath show it and the main screen's cycle start runs it.
    /// </summary>
    /// <remarks>
    /// Loading rather than running: the machine must not start cutting because a number was changed and
    /// a button pressed on this screen. The operator still starts the run from the one cycle-start
    /// control the shell has, after seeing the program in the listing.
    /// </remarks>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private void LoadIntoJob()
    {
        string name = ProgramName;

        _jobs.LoadProgram(_program.Lines, name);

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Milling_LoadedFormat", "'{0}' is loaded into the job. Press Cycle Start on the main screen to run it."),
            name);
    }

    /// <summary>
    /// What the loaded program is called: which wizard made it, and out of which operation. It travels
    /// as the job's program name, so the job bar says "밀링 마법사 · 면치기" rather than nothing.
    /// </summary>
    private string ProgramName =>
        $"{Text("Menu_MillingWizards", "Milling wizard")} · {OperationName}";

    // ── Regenerating ────────────────────────────────────

    partial void OnOperationChanged(MillingOperation value)
    {
        OnPropertyChanged(nameof(IsFace));
        OnPropertyChanged(nameof(IsRectangularPocket));
        OnPropertyChanged(nameof(IsCircularPocket));
        OnPropertyChanged(nameof(IsRectangular));
        OnPropertyChanged(nameof(OperationName));
        Rebuild();
    }

    partial void OnToolDiameterChanged(double value) => Rebuild();
    partial void OnWidthChanged(double value) => Rebuild();
    partial void OnHeightChanged(double value) => Rebuild();
    partial void OnDiameterChanged(double value) => Rebuild();
    partial void OnDepthChanged(double value) => Rebuild();
    partial void OnStepDownChanged(double value) => Rebuild();
    partial void OnStepOverPercentChanged(double value) => Rebuild();
    partial void OnFeedChanged(double value) => Rebuild();
    partial void OnPlungeFeedChanged(double value) => Rebuild();
    partial void OnSafeZChanged(double value) => Rebuild();
    partial void OnSpindleRpmChanged(double value) => Rebuild();

    /// <summary>Rebuilds the program from the parameters and tells the view what changed.</summary>
    private void Rebuild()
    {
        _program = _generator.Generate(Operation, Parameters);
        Status = string.Empty;

        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(CanLoad));
        LoadIntoJobCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The parameters the generator is given.</summary>
    private MillingParameters Parameters => new()
    {
        Width = Width,
        Height = Height,
        Diameter = Diameter,
        Depth = Depth,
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
