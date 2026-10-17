/*
 * LatheParametersViewModel.cs - part of ioSender UI library
 *
 * The numbers the console is set up with — the bar, the feeds, the spindle — and the
 * LatheParameters they add up to.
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
/// Every number on the lathe console: the bar in the chuck, the settings every cut shares, and what
/// the chosen action reads.
/// </summary>
/// <remarks>
/// <para>
/// One object for all of them because they are one thing to the program: <see cref="Parameters"/>
/// builds the <see cref="LatheParameters"/> the preview, the transpiler and the script are all written
/// from, and <see cref="Apply"/> is the way back — the script, a kept job or a material preset fills
/// the boxes and the rest of the console reads them from here.
/// </para>
/// <para>
/// A box is the operator's, so a number that changes says so (<see cref="Changed"/>) rather than
/// rebuilding anything itself: the palette redraws its figure, the console sets the sequence's
/// settings and says its sentence. Which numbers say so is the wizard's own rule — the ones a cut or
/// the settings are made of. A note being typed, or a move's axis, changes no program and wakes
/// nothing.
/// </para>
/// <para>
/// Applying a whole set of numbers at once (a script, a kept job, a material) is said once, at the
/// end, rather than once per box: twenty-six rebuilds of the same program would be twenty-six answers
/// to one change.
/// </para>
/// </remarks>
public partial class LatheParametersViewModel : ObservableObject
{
    private readonly ILatheLibrary _library;
    private readonly ILocalizationService? _localization;

    /// <summary>True while a whole set of numbers is being written, so the change is said once.</summary>
    private bool _applying;

    /// <summary>Builds the boxes on the material and thread tables the operator picks from.</summary>
    /// <param name="library">The materials and threads the console offers.</param>
    /// <param name="localization">The operator's language, or none before a view has registered one.</param>
    public LatheParametersViewModel(ILatheLibrary library, ILocalizationService? localization = null)
    {
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _localization = localization;
    }

    /// <summary>Raised when a number that a cut or a program is made of has changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised with the line the console should show as what it last did.</summary>
    public event EventHandler<string>? StatusChanged;

    /// <summary>Raised with a sentence the talk answers with, for a choice made from a table.</summary>
    public event EventHandler<string>? Announcement;

    // ── The tables the console fills a number from ──────

    /// <summary>The materials the console offers speeds for.</summary>
    public IReadOnlyList<LatheMaterialPreset> Materials => _library.Materials;

    /// <summary>The threads the console can fill a pitch from.</summary>
    public IReadOnlyList<LatheThread> Threads => _library.Threads;

    /// <summary>The material picked in the list: its speeds replace the console's own.</summary>
    [ObservableProperty]
    private LatheMaterialPreset? _selectedMaterial;

    /// <summary>The thread picked in the list: its size and pitch replace the console's own.</summary>
    [ObservableProperty]
    private LatheThread? _selectedThread;

    /// <summary>Picking a material sets its speeds and says so.</summary>
    partial void OnSelectedMaterialChanged(LatheMaterialPreset? value)
    {
        if (value is not null)
            ApplyMaterial(value, announce: true);
    }

    /// <summary>Picking a thread fills the sizes the thread step reads.</summary>
    partial void OnSelectedThreadChanged(LatheThread? value)
    {
        if (value is null)
            return;

        TargetDiameter = value.Diameter;
        Pitch = value.Pitch;
    }

    /// <summary>Applies a material's speeds, and says what was set when the operator asked for it.</summary>
    /// <param name="material">The material whose speeds are taken.</param>
    /// <param name="announce">Whether the talk answers as well as the status line.</param>
    public void ApplyMaterial(LatheMaterialPreset material, bool announce)
    {
        ArgumentNullException.ThrowIfNull(material);

        Apply(material.ApplyTo(Parameters));

        string said = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_MaterialFormat", "{0}(으)로 맞췄습니다 — 표면속도 {1} m/min, 이송 {2}, 절입 {3}."),
            material.Name, material.SurfaceSpeed, material.FeedRate, material.StepDown);

        if (announce)
            Announcement?.Invoke(this, said);

        StatusChanged?.Invoke(this, said);
    }

    // ── The bar in the chuck ────────────────────────────

    /// <summary>Outside diameter of the stock as it is set up.</summary>
    [ObservableProperty]
    private double _stockDiameter = 40;

    /// <summary>
    /// How far the stock sticks out of the jaws, in millimetres — the length of the bar the machine
    /// view draws in the chuck. Nothing the generator reads: a program is written from <c>Z0</c>
    /// against whatever bar the operator chucked, so a bar needs a back end only to be held.
    /// </summary>
    [ObservableProperty]
    private double _stockLength = 60;

    // ── The settings every cut shares ───────────────────

    /// <summary>Cutting feed every cut in the sequence shares.</summary>
    [ObservableProperty]
    private double _feed = 200;

    /// <summary>Feed used while entering the material.</summary>
    [ObservableProperty]
    private double _plungeFeed = 50;

    /// <summary>How much radius one pass takes off.</summary>
    [ObservableProperty]
    private double _stepDown = 1;

    /// <summary>How far the tool clears the work.</summary>
    [ObservableProperty]
    private double _clearance = 2;

    /// <summary>Width of the grooving tool.</summary>
    [ObservableProperty]
    private double _toolWidth = 3;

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

    /// <summary>Ceiling for the speed the surface speed asks for.</summary>
    [ObservableProperty]
    private double _maxRpm = 2000;

    /// <summary>Which block the threading program is written with.</summary>
    [ObservableProperty]
    private ThreadMethod _threadMethod = ThreadMethod.CannedCycle;

    /// <summary>Whether threading is written as one canned cycle.</summary>
    public bool IsCannedThread => ThreadMethod == ThreadMethod.CannedCycle;

    /// <summary>Whether threading is written as one synchronised pass per block.</summary>
    public bool IsRepeatedThread => ThreadMethod == ThreadMethod.RepeatedPasses;

    /// <summary>Choose the spindle speed mode; the view's radios carry one each.</summary>
    [RelayCommand]
    private void SelectSpindleMode(string? mode)
    {
        if (Enum.TryParse(mode, out SpindleSpeedMode parsed) && Enum.IsDefined(parsed))
            SpindleMode = parsed;
    }

    /// <summary>Choose how a thread is written; the view's radios carry one each.</summary>
    [RelayCommand]
    private void SelectThreadMethod(string? method)
    {
        if (Enum.TryParse(method, out ThreadMethod parsed) && Enum.IsDefined(parsed))
            ThreadMethod = parsed;
    }

    // ── What the chosen action reads ────────────────────

    /// <summary>Diameter at the near end of the cut (turning), or the bore already there (boring).</summary>
    [ObservableProperty]
    private double _startDiameter = 20;

    /// <summary>Diameter at the far end — different from the start makes a taper.</summary>
    [ObservableProperty]
    private double _endDiameter = 20;

    /// <summary>The groove's core, the finished bore, or a thread's nominal size.</summary>
    [ObservableProperty]
    private double _targetDiameter = 30;

    /// <summary>How far the cut reaches along Z.</summary>
    [ObservableProperty]
    private double _length = 20;

    /// <summary>How much to take off the end face.</summary>
    [ObservableProperty]
    private double _depth = 1;

    /// <summary>How wide the groove is.</summary>
    [ObservableProperty]
    private double _grooveWidth = 3;

    /// <summary>Thread pitch in millimetres.</summary>
    [ObservableProperty]
    private double _pitch = 1.5;

    /// <summary>How many passes to cut the thread in.</summary>
    [ObservableProperty]
    private int _threadPasses = 4;

    /// <summary>Where a move goes, as the operator typed it — empty leaves that axis where it is.</summary>
    [ObservableProperty]
    private string _moveX = string.Empty;

    /// <summary>Where a move goes along Z, as the operator typed it.</summary>
    [ObservableProperty]
    private string _moveZ = string.Empty;

    /// <summary>Speed for a spindle action, in rpm. Zero follows the console's own speed.</summary>
    [ObservableProperty]
    private double _actionRpm;

    /// <summary>Whether a spindle action turns the work clockwise.</summary>
    [ObservableProperty]
    private bool _actionClockwise = true;

    /// <summary>How long a pause waits, in seconds.</summary>
    [ObservableProperty]
    private double _dwellSeconds = 1;

    /// <summary>What a note says.</summary>
    [ObservableProperty]
    private string _commentText = string.Empty;

    // ── The numbers as the program sees them ────────────

    /// <summary>The parameters the pictures, the settings and the transpiler are given.</summary>
    public LatheParameters Parameters => new()
    {
        StockDiameter = StockDiameter,
        StockLength = StockLength,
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
    /// Writes a whole set of numbers onto the boxes — what a script, a kept job or a material does — and
    /// says so once, at the end.
    /// </summary>
    /// <param name="settings">The numbers to take.</param>
    public void Apply(LatheParameters settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        _applying = true;

        try
        {
            StockDiameter = settings.StockDiameter;
            StockLength = settings.StockLength;
            StartDiameter = settings.StartDiameter;
            EndDiameter = settings.EndDiameter;
            TargetDiameter = settings.TargetDiameter;
            Length = settings.Length;
            Depth = settings.Depth;
            ToolWidth = settings.ToolWidth;
            GrooveWidth = settings.GrooveWidth;
            Pitch = settings.Pitch;
            ThreadPasses = settings.ThreadPasses;
            StepDown = settings.StepDown;
            Feed = settings.FeedRate;
            PlungeFeed = settings.PlungeFeedRate;
            Clearance = settings.Clearance;
            SpindleMode = settings.SpindleMode;
            SpindleRpm = settings.SpindleRpm;
            SurfaceSpeed = settings.SurfaceSpeed;
            MaxRpm = settings.MaxRpm;
            ThreadMethod = settings.ThreadMethod;
        }
        finally
        {
            _applying = false;
        }

        Raise();
    }

    /// <summary>Says that a number a program is made of has changed, unless a whole set is being written.</summary>
    private void Raise()
    {
        if (!_applying)
            Changed?.Invoke(this, EventArgs.Empty);
    }

    partial void OnStockDiameterChanged(double value) => Raise();
    partial void OnStockLengthChanged(double value) => Raise();
    partial void OnFeedChanged(double value) => Raise();
    partial void OnPlungeFeedChanged(double value) => Raise();
    partial void OnStepDownChanged(double value) => Raise();
    partial void OnClearanceChanged(double value) => Raise();
    partial void OnToolWidthChanged(double value) => Raise();
    partial void OnSpindleRpmChanged(double value) => Raise();
    partial void OnSurfaceSpeedChanged(double value) => Raise();
    partial void OnMaxRpmChanged(double value) => Raise();
    partial void OnStartDiameterChanged(double value) => Raise();
    partial void OnEndDiameterChanged(double value) => Raise();
    partial void OnTargetDiameterChanged(double value) => Raise();
    partial void OnLengthChanged(double value) => Raise();
    partial void OnDepthChanged(double value) => Raise();
    partial void OnGrooveWidthChanged(double value) => Raise();
    partial void OnPitchChanged(double value) => Raise();
    partial void OnThreadPassesChanged(int value) => Raise();

    /// <summary>The mode's own members, so a switch moves the radio buttons with it.</summary>
    partial void OnSpindleModeChanged(SpindleSpeedMode value)
    {
        OnPropertyChanged(nameof(IsFixedSpeed));
        OnPropertyChanged(nameof(IsConstantSurface));
        Raise();
    }

    /// <summary>The method's own members, so a switch moves the radio buttons with it.</summary>
    partial void OnThreadMethodChanged(ThreadMethod value)
    {
        OnPropertyChanged(nameof(IsCannedThread));
        OnPropertyChanged(nameof(IsRepeatedThread));
        Raise();
    }

    /// <summary>
    /// A UI string in the operator's language. The console's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — falling back to
    /// English where no UI framework registered a service.
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
