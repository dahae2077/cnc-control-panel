/*
 * LatheViewModel.cs - part of ioSender UI library
 *
 * The lathe console: the action the operator is about to take, the numbers it takes, the sequence the
 * pressed buttons build up, the programme that sequence transpiles to, and the Korean script it saves
 * as.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The lathe console — the wizard's CAM behind buttons, driven the way the machine is driven by hand.
/// </summary>
/// <remarks>
/// <para>
/// The operator picks an action (a move, a cut, the spindle, a pause or a note) and presses
/// <b>지금 실행</b> to take it now or <b>시퀀스에 추가</b> to stack it up for later. Either way the
/// action becomes a step (<see cref="LatheStep"/>) and the steps become a program through the
/// transpiler (<see cref="ILatheTranspiler"/>) — the operator never types a G-word.
/// </para>
/// <para>
/// The picture and the program are rebuilt as the numbers change, exactly as the wizard did, because
/// the promise is the wizard's: what is on screen is what will run. A machining action shows the cut
/// the wizard would draw; a move, the spindle, a pause or a note carries no drawing.
/// </para>
/// <para>
/// Nothing is streamed here: the buttons hand the transpiled program to the one place in the app that
/// streams lines (<see cref="IJobRunner"/>). <b>지금 실행</b> and <b>전체 실행</b> also start it, which
/// is what "interactive" means — the operator pressed a button and meant it; <b>작업에 적재</b> only
/// loads, for running from the main screen's own cycle start.
/// </para>
/// </remarks>
public partial class LatheViewModel : ObservableObject
{
    private readonly ILathePreviewBuilder _previewBuilder;
    private readonly ILatheSceneBuilder _scenes;
    private readonly IControllerProtocol _controller;
    private readonly IMachineState _machine;
    private readonly ILatheTranspiler _transpiler;
    private readonly ILatheScript _script;
    private readonly ILatheNarrator _narrator;
    private readonly ILatheValidator _validator;
    private readonly ILatheLibrary _library;
    private readonly IJobRunner _jobs;
    private readonly IUiDispatcher _dispatcher;
    private readonly IFileDialogService? _fileDialogs;
    private readonly ILocalizationService? _localization;
    private readonly IShellNavigation? _navigation;
    private readonly LatheJobStore _store;

    /// <summary>The boxes the drawing carries, one per size it can edit.</summary>
    private readonly List<LatheFieldViewModel> _fields;

    /// <summary>The picture of the action's cut, built from the same numbers as the program.</summary>
    private LathePreview _preview = LathePreview.Invalid(0);

    /// <summary>The cuts taken off the bar, in the order they were taken.</summary>
    private readonly List<LatheStep> _taken = [];

    /// <summary>The bar in the chuck, or nothing until the operator says what they put in it.</summary>
    private LatheStock _stock = LatheStock.None;

    /// <summary>Where the controller last said the tool stands, or null before it has said.</summary>
    private LatheTool? _tool;

    /// <summary>How far the machine's own slides go, as the controller reports it.</summary>
    private LatheTravel _travel = LatheTravel.None;

    /// <summary>The picture of the machine doing the job — what the bar looks like now.</summary>
    private LatheScene _scene = LatheScene.Empty;

    /// <summary>The script and the program side by side, with the map that ties a line of one to the other.</summary>
    private LatheProgramMap _map = LatheProgramMap.Empty;

    /// <summary>True while the console is the one moving the panes' lines, so the two do not chase each other.</summary>
    private bool _syncingLines;

    /// <summary>
    /// The last step of the sequence that has been taken off the bar, counted from zero (-1 for none).
    /// </summary>
    /// <remarks>
    /// A running sequence is reported by the program line the machine has reached, which says which
    /// step is under the tool; everything up to and including it is what the picture shows as cut. It
    /// is reset when a run starts, so running the same program twice takes the cuts twice — which is
    /// what the machine does.
    /// </remarks>
    private int _takenThrough = -1;

    /// <summary>
    /// Builds the console on the list, the machine view, the wizard's CAM and the job it hands programs
    /// to.
    /// </summary>
    public LatheViewModel(LatheSequenceViewModel sequence, ILathePreviewBuilder previewBuilder,
                          ILatheSceneBuilder scenes, IControllerProtocol controller, IMachineState machine,
                          ILatheTranspiler transpiler, ILatheScript script,
                          LatheConversationViewModel conversation, ILatheNarrator narrator,
                          ILatheValidator validator, ILatheLibrary library, IJobRunner jobs,
                          IFileDialogService? fileDialogs = null, ILocalizationService? localization = null,
                          IShellNavigation? navigation = null, IUiDispatcher? dispatcher = null,
                          IAppConfigService? config = null)
    {
        Sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));
        _previewBuilder = previewBuilder ?? throw new ArgumentNullException(nameof(previewBuilder));
        _scenes = scenes ?? throw new ArgumentNullException(nameof(scenes));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _transpiler = transpiler ?? throw new ArgumentNullException(nameof(transpiler));
        _script = script ?? throw new ArgumentNullException(nameof(script));
        Conversation = conversation ?? throw new ArgumentNullException(nameof(conversation));
        _narrator = narrator ?? throw new ArgumentNullException(nameof(narrator));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _fileDialogs = fileDialogs;
        _localization = localization;
        _navigation = navigation;
        _store = new LatheJobStore(config, script);
        _fields = BuildFields();

        Sequence.Changed += (_, _) => RefreshFromSequence();

        // The job is kept between sessions as it is built — the steps are what change a job, not the
        // numbers the next cut is tried with, so the list's own change is what writes it out.
        Sequence.Steps.CollectionChanged += (_, _) => Keep();

        // The script and program panes follow the run the way the main screen's listing does, so they
        // need the same signal. The runner reports from its streaming task, so it is marshalled.
        _jobs.StateChanged += OnJobStateChanged;

        // The machine view follows the controller: the reported position puts the tool in the picture,
        // which is what makes a jog move it, and the reported travel limits are the machine's own
        // stroke — the bed and the cross slide the operator set on their controller.
        _controller.StateChanged += OnStateChanged;

        Rebuild();
        OfferLastJob();
    }

    /// <summary>The sequence the buttons build, and the list the console shows.</summary>
    public LatheSequenceViewModel Sequence { get; }

    /// <summary>The talk the console has with its operator: a line in, a step added, a sentence back.</summary>
    public LatheConversationViewModel Conversation { get; }

    // ── The action the operator is about to take ────────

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

    // ── The numbers the settings and the action take ────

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

    // ── What the action adds up to ──────────────────────

    /// <summary>The picture of the action's cut. Drawn by the view, not turned into pixels here.</summary>
    public LathePreview Preview => _preview;

    /// <summary>
    /// The picture of the machine doing the job: the bar in the chuck, what the cuts taken so far have
    /// left of it, where the tool stands, and how far the slides go. Built by Core
    /// (<see cref="ILatheSceneBuilder"/>) from the same material builder the program's cuts come from,
    /// so what is on screen cannot promise a cut the program would not make.
    /// </summary>
    public LatheScene Scene => _scene;

    /// <summary>Whether a bar is chucked — the machine view is an empty machine until one is.</summary>
    public bool HasStock => _stock.IsUsable;

    /// <summary>Whether the controller has told us how far the machine's slides go.</summary>
    public bool HasStroke => _travel.IsKnown;

    /// <summary>
    /// The machine's stroke in the operator's own words, or empty while the controller has not said.
    /// </summary>
    /// <remarks>
    /// Grbl stores the travel limits in machine coordinates, where the machine origin sits at the top of
    /// the travel — so the two numbers are the ones the operator set in their own controller
    /// (<c>$130</c> and <c>$132</c>), which is exactly what makes the picture of the machine
    /// <em>their</em> machine.
    /// </remarks>
    public string StrokeText => _travel.IsKnown
        ? string.Format(CultureInfo.CurrentCulture, Text("Lathe_StrokeFormat", "Stroke X {0} · Z {1} mm"),
            _travel.Cross.ToString("0.#", CultureInfo.CurrentCulture),
            _travel.Bed.ToString("0.#", CultureInfo.CurrentCulture))
        : string.Empty;

    /// <summary>The boxes the drawing carries, one per size the operator can change.</summary>
    public IReadOnlyList<LatheFieldViewModel> DimensionFields => _fields;

    /// <summary>The step the finished part is drawn in, for the view.</summary>
    public int LastStepIndex => _preview.LastStageIndex;

    /// <summary>The transpiled program the sequence is, one line per row.</summary>
    public string Program => Sequence.Program;

    /// <summary>What the sequence is, in one line.</summary>
    public string Summary => Sequence.Summary;

    /// <summary>Why there is no program, or empty while there is one.</summary>
    public string Error => Sequence.Error;

    /// <summary>Whether there is a sequence to run.</summary>
    public bool CanRun => Sequence.CanRun;

    // ── The talk ────────────────────────────────────────

    /// <summary>Whether the console is empty — an empty sequence shows the guide instead of a list.</summary>
    public bool ShowGuide => Sequence.IsEmpty;

    /// <summary>
    /// The step the action on screen would add, said as a sentence — the console's answer to "이걸
    /// 눌러도 되나", before the press.
    /// </summary>
    public string Echo { get; private set; } = string.Empty;

    /// <summary>The sequence in one line, in the operator's words.</summary>
    public string Words => _narrator.Sequence(SequenceSnapshot);

    /// <summary>The settings every step shares, in one line.</summary>
    public string SettingsWords => _narrator.Settings(Parameters);

    /// <summary>What the sequence would run into, in one line, or empty when it is sound.</summary>
    public string WarningText { get; private set; } = string.Empty;

    /// <summary>Whether the sequence raises anything the operator should hear about.</summary>
    public bool HasWarnings => WarningText.Length > 0;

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

    /// <summary>
    /// Says the line the operator typed: the console reads it, adds the step it named and answers with
    /// the step said back — the whole of "말로 시키고, 되읽어 확인한다".
    /// </summary>
    [RelayCommand]
    private void Say()
    {
        string said = Conversation.Command.Trim();

        if (IsContinue(said))
        {
            Conversation.Record(said);
            Conversation.Command = string.Empty;
            Restore();
            return;
        }

        LatheChatOutcome outcome = Conversation.Submit(said, Parameters);

        if (outcome.Material is LatheMaterialPreset material)
        {
            ApplyMaterial(material, announce: false);
            return;
        }

        if (outcome.Step is not LatheStep step)
            return;

        Sequence.Add(step);
        Take(step);

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_SaidFormat", "말한 대로 단계를 넣었습니다 — {0}"), _narrator.Summary(step, Parameters));
    }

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

    /// <summary>Whether a line asks for the job the console kept from the last session.</summary>
    private static bool IsContinue(string said) => said is "이어서" or "계속" or "불러오기" or "지난 작업";

    /// <summary>Applies a material's speeds, and says what was set when the operator asked for it.</summary>
    private void ApplyMaterial(LatheMaterialPreset material, bool announce)
    {
        ApplySettings(material.ApplyTo(Parameters));

        string said = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_MaterialFormat", "{0}(으)로 맞췄습니다 — 표면속도 {1} m/min, 이송 {2}, 절입 {3}."),
            material.Name, material.SurfaceSpeed, material.FeedRate, material.StepDown);

        if (announce)
            Conversation.Announce(said);

        Status = said;
    }

    // ── The job the console keeps between sessions ──────

    /// <summary>
    /// Offers the job the console was closed with instead of loading it: a console that comes up with
    /// a program already in it makes the next press a surprise. The operator says 이어서 when they
    /// mean it.
    /// </summary>
    private void OfferLastJob()
    {
        LatheSequence? last = _store.Load();

        if (last is null || last.IsEmpty)
            return;

        Conversation.Announce(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatLastJobFormat",
                "지난 작업이 있습니다 — {0}단계. 이어서 하려면 '이어서'라고 하세요."),
            last.Steps.Count));
    }

    /// <summary>Loads the job the console was closed with — its settings and its steps.</summary>
    private void Restore()
    {
        LatheSequence? last = _store.Load();

        if (last is null || last.IsEmpty)
        {
            Conversation.Announce(Text("Lathe_ChatNoLastJob", "불러올 지난 작업이 없습니다."));
            return;
        }

        ApplySettings(last.Settings);
        Sequence.Replace(last.Steps);

        Conversation.Announce(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatRestoredFormat", "지난 작업을 불러왔습니다 — {0}단계."), last.Steps.Count));
    }

    /// <summary>Keeps the job as it stands, so the next session can be offered it.</summary>
    private void Keep() => _store.Keep(SequenceSnapshot);

    /// <summary>What the console last did — the note that tells the operator what happened.</summary>
    [ObservableProperty]
    private string _status = string.Empty;

    // ── Editing a step ──────────────────────────────────

    /// <summary>
    /// The step the console is changing, or <c>null</c> when a press adds a new one.
    /// </summary>
    /// <remarks>
    /// Editing loads the step's own action and numbers back into the palette — the operator fixes the
    /// number they are looking at rather than retyping the whole action — and the add press becomes an
    /// apply press until the edit is applied or cancelled. Nothing about the sequence changes until
    /// then, so looking at a step is not editing it.
    /// </remarks>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private LatheStepViewModel? _editingStep;

    /// <summary>Whether a step is being changed rather than a new one being added.</summary>
    public bool IsEditing => EditingStep is not null;

    // ── The bar in the chuck ────────────────────────────

    /// <summary>
    /// Chucks a bar of the sizes on screen, which is what the machine view draws in the jaws from then
    /// on. Until one is added the picture is an empty machine: a lathe job is one piece of material, so
    /// there is nothing to cut until the operator says what they have put in the chuck.
    /// </summary>
    [RelayCommand]
    private void AddStock()
    {
        if (StockDiameter <= 0 || StockLength <= 0)
        {
            Status = Text("Lathe_StockNeedsSize", "A bar needs a diameter and a length, both over zero.");
            return;
        }

        _stock = new LatheStock(StockDiameter, StockLength);

        // A new bar is a new job: the cuts the last one took are not on this one.
        _taken.Clear();
        _takenThrough = -1;
        RedrawMachine();

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StockAddedFormat", "A Ø{0} × {1} mm bar is chucked."),
            StockDiameter.ToString("0.###", CultureInfo.CurrentCulture),
            StockLength.ToString("0.###", CultureInfo.CurrentCulture));
    }

    /// <summary>Takes the bar back out: the machine view is an empty machine again.</summary>
    [RelayCommand]
    private void RemoveStock()
    {
        _stock = LatheStock.None;

        // Nothing is being cut any more, so the cuts that were taken are not on a bar that is not there.
        _taken.Clear();
        _takenThrough = -1;
        RedrawMachine();

        Status = Text("Lathe_StockRemoved", "The bar is out of the chuck.");
    }

    /// <summary>Records that a cut has been taken off the bar, and redraws what is left.</summary>
    /// <remarks>
    /// Only cuts are recorded: a rapid, the spindle, a pause or a note takes nothing off, so adding them
    /// would leave the picture saying more had been cut than has been.
    /// </remarks>
    private void Take(LatheStep step)
    {
        if (step.Operation is null)
            return;

        _taken.Add(step);
        RedrawMachine();
    }

    // ── Adding, editing and running ─────────────────────

    /// <summary>
    /// Stack the action up as a step of the sequence. The list rebuilds the program from it, so the
    /// operator sees the GCode the press added before anything runs.
    /// </summary>
    [RelayCommand]
    private void AddStep()
    {
        if (!TryBuildStep(out LatheStep step))
            return;

        Sequence.Add(step);
        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_AddedFormat", "'{0}' is added to the sequence."), ActionName);
    }

    /// <summary>
    /// Load a step of the sequence back into the palette to change it: its action is picked, its own
    /// numbers go into the fields, and the add press becomes an apply press. The row is marked as the
    /// one being edited, so the operator can see which step the palette belongs to.
    /// </summary>
    [RelayCommand]
    private void EditStep(LatheStepViewModel? step)
    {
        if (step is null)
            return;

        LoadStep(step.Step);
        EditingStep = step;

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_EditingFormat", "Editing step {0} — change the numbers and press apply."),
            step.Number);
    }

    /// <summary>Put the changed numbers back where the step stands, in its own place in the order.</summary>
    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void ApplyEdit()
    {
        if (EditingStep is not { } target || !TryBuildStep(out LatheStep step))
            return;

        int number = target.Number;

        Sequence.Replace(target, step);
        EditingStep = null;

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_EditedFormat", "Step {0} is updated."), number);
    }

    /// <summary>Leave the step as it was and go back to adding: what was typed into the palette is dropped.</summary>
    [RelayCommand(CanExecute = nameof(IsEditing))]
    private void CancelEdit()
    {
        EditingStep = null;
        Status = string.Empty;
    }

    /// <summary>The edit commands only exist while a step is being edited.</summary>
    partial void OnEditingStepChanged(LatheStepViewModel? value)
    {
        ApplyEditCommand.NotifyCanExecuteChanged();
        CancelEditCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Writes a step's own action and numbers back onto the console's fields — what editing a step
    /// loads. Only the fields that action reads are touched, so editing a pause does not blank out the
    /// diameters a turn was set up with.
    /// </summary>
    private void LoadStep(LatheStep step)
    {
        Action = step.Type;

        if (NeedsMove)
        {
            MoveX = Axis(step.X);
            MoveZ = Axis(step.Z);
        }

        if (NeedsStartDiameter)
            StartDiameter = step.StartDiameter;
        if (NeedsEndDiameter)
            EndDiameter = step.EndDiameter;
        if (NeedsTargetDiameter)
            TargetDiameter = step.TargetDiameter;
        if (NeedsLength)
            Length = step.Length;
        if (NeedsDepth)
            Depth = step.Depth;
        if (NeedsGrooveWidth)
            GrooveWidth = step.GrooveWidth;

        if (NeedsThread)
        {
            Pitch = step.Pitch;
            ThreadPasses = step.ThreadPasses;
        }

        if (IsSpindleOn)
        {
            ActionRpm = step.SpindleRpm;
            ActionClockwise = step.Clockwise;
        }

        if (IsDwell)
            DwellSeconds = step.DwellSeconds;

        if (IsComment)
            CommentText = step.Text ?? string.Empty;
    }

    /// <summary>An axis as the palette's box shows it, or empty when the move does not set it.</summary>
    private static string Axis(double? value) =>
        value is double given ? given.ToString("0.###", CultureInfo.CurrentCulture) : string.Empty;

    /// <summary>
    /// Take the action now: the step is transpiled on its own and run through the job, without joining
    /// the sequence. This is what makes the console a semi-automatic mode — the operator pressed the
    /// button and meant it.
    /// </summary>
    /// <remarks>
    /// It goes through the job runner like every other run, so it keeps the sender's flow control, the
    /// progress and the stop; what it does not do is wait for the main screen's cycle start. The step
    /// does not join the sequence: an action tried on the spot is not part of the program.
    /// </remarks>
    [RelayCommand]
    private async Task RunNowAsync()
    {
        if (_jobs.State == JobState.Running)
        {
            Status = Text("Lathe_Busy", "A program is running — stop it before starting another.");
            return;
        }

        if (!TryBuildStep(out LatheStep step))
            return;

        LatheProgram program = _transpiler.Transpile(
            new LatheSequence { Settings = Parameters, Steps = [step] });

        if (!program.IsValid)
        {
            Status = Reason(program.Error);
            return;
        }

        // The machine cut it, so the picture takes it off the bar — and only when the controller
        // actually ran it: a refused or failed run leaves the bar as it was.
        if (await LoadAndStartAsync(program, ProgramName(ActionName)))
            Take(step);
    }

    /// <summary>
    /// Send the action to the main screen: its own program — one step — is loaded into the job, and the
    /// shell is asked for the main screen, where the operator reviews it and starts it with cycle start.
    /// </summary>
    /// <remarks>
    /// Loading rather than running is deliberate, and it is the wizard's own contract: the console is
    /// where a program is <em>made</em>, the main screen is where it is <em>run</em>. A press next to a
    /// number must not start the machine — the operator starts it from the one cycle-start control the
    /// shell has, after seeing the program in the listing. The export does not join the sequence: it
    /// sends the one action that is on screen, so it can be tried without disturbing what was built up.
    /// </remarks>
    [RelayCommand]
    private void ExportToMain()
    {
        if (!TryBuildStep(out LatheStep step))
            return;

        LatheProgram program = _transpiler.Transpile(
            new LatheSequence { Settings = Parameters, Steps = [step] });

        if (!program.IsValid)
        {
            Status = Reason(program.Error);
            return;
        }

        string name = ProgramName(ActionName);

        _jobs.LoadProgram(program.Lines, name);
        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ExportedFormat",
                "'{0}' is loaded into the job — press Cycle Start on the main screen to run it."),
            name);

        _navigation?.ShowMainScreen();
    }

    /// <summary>Run the whole sequence: the program the buttons built, loaded and started together.</summary>
    [RelayCommand]
    private async Task RunAllAsync()
    {
        if (_jobs.State == JobState.Running)
        {
            Status = Text("Lathe_Busy", "A program is running — stop it before starting another.");
            return;
        }

        if (!CanRun)
        {
            Status = Error.Length > 0 ? Error : Text("Lathe_NothingToRun", "The sequence is empty.");
            return;
        }

        await LoadAndStartAsync(SnapshotProgram, ProgramName(Text("Lathe_Sequence", "Sequence")));
    }

    /// <summary>
    /// Load the sequence into the job without starting it, and show the screen that runs it: how a
    /// generated program is reviewed and started exactly the way a file is.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void LoadIntoJob()
    {
        if (!CanRun)
            return;

        _jobs.LoadProgram(SequenceSnapshot.Steps.Count == 0 ? [] : SnapshotProgram.Lines,
            ProgramName(Text("Lathe_Sequence", "Sequence")));

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_LoadedFormat", "'{0}' is loaded into the job. Press Cycle Start on the main screen to run it."),
            ProgramName(Text("Lathe_Sequence", "Sequence")));

        _navigation?.ShowMainScreen();
    }

    /// <summary>
    /// Loads a program and starts it, staying on the console so the next button is at hand. Returns
    /// whether it ran: a program the controller refused cut nothing.
    /// </summary>
    private async Task<bool> LoadAndStartAsync(LatheProgram program, string name)
    {
        _jobs.LoadProgram(program.Lines, name);
        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_RunningFormat", "'{0}' is running."), name);

        try
        {
            await _jobs.StartAsync();
            Status = string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_DoneFormat", "'{0}' is done."), name);
            return true;
        }
        catch (Exception ex)
        {
            Status = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// The step the current action and numbers make. A move with no axis named is a press that would
    /// do nothing, so it is refused with a word rather than added as an empty rapid.
    /// </summary>
    private bool TryBuildStep(out LatheStep step)
    {
        step = BuildStep();

        if (NeedsMove && step.X is null && step.Z is null)
        {
            Status = Text("Lathe_MoveNeedsAxis", "A move needs an X, a Z, or both.");
            return false;
        }

        return true;
    }

    /// <summary>The step the current action makes out of the numbers on screen.</summary>
    private LatheStep BuildStep() => Action switch
    {
        LatheStepType.Rapid => LatheStep.Rapid(Move(MoveX), Move(MoveZ)),
        LatheStepType.Feed => LatheStep.Feed(Move(MoveX), Move(MoveZ)),
        LatheStepType.Facing => LatheStep.Facing(Depth),
        LatheStepType.Turning => LatheStep.Turning(StartDiameter, EndDiameter, Length),
        LatheStepType.Profiling => LatheStep.Profiling(TargetDiameter, Length),
        LatheStepType.Grooving => LatheStep.Grooving(TargetDiameter, Length, GrooveWidth),
        LatheStepType.Boring => LatheStep.Boring(StartDiameter, TargetDiameter, Length),
        LatheStepType.Threading => LatheStep.Threading(TargetDiameter, Pitch, Length, ThreadPasses),
        LatheStepType.SpindleOn => LatheStep.SpindleOn(ActionRpm, ActionClockwise),
        LatheStepType.SpindleOff => LatheStep.SpindleOff(),
        LatheStepType.Dwell => LatheStep.Dwell(DwellSeconds),
        _ => LatheStep.Comment(CommentText),
    };

    /// <summary>An axis as the operator typed it, or <c>null</c> when the box is empty or unreadable.</summary>
    private static double? Move(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value)
            ? value
            : null;

    // ── The Korean script ───────────────────────────────

    /// <summary>The sequence as the operator's own Korean text — editable, and what is saved to a file.</summary>
    [ObservableProperty]
    private string _scriptText = string.Empty;

    /// <summary>
    /// Read the script back into the sequence: the settings and the steps both come from the text, and
    /// the program is rebuilt from them. A line that cannot be read is reported by number.
    /// </summary>
    [RelayCommand]
    private void ApplyScript()
    {
        LatheScriptResult result = _script.Read(ScriptText);

        if (!result.Ok)
        {
            LatheScriptIssue issue = result.Issues.Count > 0
                ? result.Issues[0]
                : new LatheScriptIssue(0, LatheScriptError.UnknownStep);

            Status = string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_ScriptErrorFormat", "Line {0}: {1}"), issue.Line, ScriptReason(issue.Error));
            return;
        }

        ApplySettings(result.Sequence!.Settings);
        Sequence.Replace(result.Sequence.Steps);
        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ScriptAppliedFormat", "Read {0} steps from the script."), result.Sequence.Steps.Count);
    }

    /// <summary>Write the sequence to a file, as the operator's Korean text.</summary>
    [RelayCommand]
    private void SaveScript()
    {
        string? path = _fileDialogs?.SaveFile(
            Text("Lathe_ScriptSave", "Save script"),
            Text("Lathe_ScriptFilter", "Lathe script (*.lathe.txt)|*.lathe.txt|All files (*.*)|*.*"),
            ProgramName(Text("Lathe_Sequence", "Sequence")).Replace('·', '-').Trim() + ".lathe.txt");

        if (path is null)
            return;

        try
        {
            File.WriteAllText(path, _script.Write(SequenceSnapshot));
            Status = string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_SavedFormat", "Saved to {0}."), path);
        }
        catch (Exception ex)
        {
            Status = ex.Message;
        }
    }

    /// <summary>Open a script file and read it into the sequence through the same path as the editor.</summary>
    [RelayCommand]
    private void OpenScript()
    {
        string? path = _fileDialogs?.OpenFile(
            Text("Lathe_ScriptOpen", "Open script"),
            Text("Lathe_ScriptFilter", "Lathe script (*.lathe.txt)|*.lathe.txt|All files (*.*)|*.*"));

        if (path is null)
            return;

        try
        {
            ScriptText = File.ReadAllText(path);
            ApplyScript();

            // The read's own message (a line number, or the count) is what matters; the file's name is
            // added so the operator knows which one they opened.
            Status = string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_OpenedFormat", "Opened {0}. {1}"), path, Status);
        }
        catch (Exception ex)
        {
            Status = ex.Message;
        }
    }

    /// <summary>Puts the current sequence back into the editor, replacing whatever was typed.</summary>
    [RelayCommand]
    private void RefreshScript()
    {
        ScriptText = _script.Write(SequenceSnapshot);
        Status = Text("Lathe_ScriptRefreshed", "The script is rebuilt from the sequence.");
    }

    // ── Rebuilding ──────────────────────────────────────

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
    partial void OnStockLengthChanged(double value) => Rebuild();
    partial void OnFeedChanged(double value) => Rebuild();
    partial void OnPlungeFeedChanged(double value) => Rebuild();
    partial void OnStepDownChanged(double value) => Rebuild();
    partial void OnClearanceChanged(double value) => Rebuild();
    partial void OnToolWidthChanged(double value) => Rebuild();
    partial void OnSpindleRpmChanged(double value) => Rebuild();
    partial void OnSurfaceSpeedChanged(double value) => Rebuild();
    partial void OnMaxRpmChanged(double value) => Rebuild();
    partial void OnStartDiameterChanged(double value) => Rebuild();
    partial void OnEndDiameterChanged(double value) => Rebuild();
    partial void OnTargetDiameterChanged(double value) => Rebuild();
    partial void OnLengthChanged(double value) => Rebuild();
    partial void OnDepthChanged(double value) => Rebuild();
    partial void OnGrooveWidthChanged(double value) => Rebuild();
    partial void OnPitchChanged(double value) => Rebuild();
    partial void OnThreadPassesChanged(int value) => Rebuild();

    /// <summary>Rebuilds the pictures, the settings and the program from the numbers on screen.</summary>
    private void Rebuild()
    {
        _preview = _previewBuilder.Build(Operation, Parameters);
        PlaceFields();
        Status = string.Empty;

        RedrawMachine();

        Sequence.SetSettings(Parameters);

        Echo = _narrator.Step(BuildStep(), Parameters);
        RefreshWarnings();

        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(LastStepIndex));
        OnPropertyChanged(nameof(Echo));
        OnPropertyChanged(nameof(SettingsWords));
        OnPropertyChanged(nameof(WarningText));
        OnPropertyChanged(nameof(HasWarnings));
    }

    /// <summary>
    /// Reads the sequence against the bar and the stroke, in one line the operator can act on: which
    /// step, which axis, and by how much. Nothing is refused — the console says what it sees.
    /// </summary>
    private void RefreshWarnings()
    {
        IReadOnlyList<LatheWarning> warnings = _validator.Check(SequenceSnapshot, _travel);

        WarningText = string.Join(" · ", warnings.Take(3).Select(Describe));

        if (warnings.Count > 3)
        {
            WarningText += " " + string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_MoreWarningsFormat", "외 {0}건"), warnings.Count - 3);
        }
    }

    /// <summary>One warning as a sentence.</summary>
    private string Describe(LatheWarning warning) => warning.Kind switch
    {
        LatheWarningKind.NoStock =>
            Text("Lathe_WarnNoStock", "소재가 없습니다 — 소재를 먼저 걸어 주세요."),

        LatheWarningKind.ChuckCollision => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_WarnChuckFormat", "{0}단계가 바 뒤로 들어갑니다 — Z {1}, 바는 {2}까지."),
            warning.StepIndex + 1, warning.Value, warning.Limit),

        LatheWarningKind.StrokeExceeded => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_WarnStrokeFormat", "{0}단계가 {1} 스트로크를 넘습니다 — {2}, 한계 {3}."),
            warning.StepIndex + 1, warning.Axis, warning.Value, warning.Limit),

        _ => Text("Lathe_WarnSpindle", "표면속도에 상한이 없습니다 — 상한 회전수를 정하세요."),
    };

    /// <summary>
    /// Draws the machine view again from the bar, the cuts taken off it and where the tool stands.
    /// </summary>
    /// <remarks>
    /// A bar that is already chucked follows the sizes on screen: turning the diameter of the bar in the
    /// chuck is turning a different bar, so the picture has to show the one that is there. Nothing is
    /// rebuilt here when there is no bar: the scene then is an empty machine, which is what the operator
    /// sees until they add one.
    /// </remarks>
    private void RedrawMachine()
    {
        if (_stock.IsUsable)
            _stock = new LatheStock(StockDiameter, StockLength);

        _scene = _scenes.Build(_stock, _taken, Cut, Parameters, _tool, _travel);

        OnPropertyChanged(nameof(Scene));
        OnPropertyChanged(nameof(HasStock));
        OnPropertyChanged(nameof(HasStroke));
        OnPropertyChanged(nameof(StrokeText));
    }

    /// <summary>
    /// What the sequence changed about: the program, the editor that mirrors it, and the map that ties
    /// the two views together — a step is one line of the script and a block of lines of the program.
    /// </summary>
    private void RefreshFromSequence()
    {
        LatheScriptOutline outline = _script.Outline(SequenceSnapshot);
        LatheProgram program = Sequence.Transpiled;

        // An invalid program has no blocks to tie to, so there is nothing to line up.
        _map = program.IsValid ? LatheProgramMap.Build(outline, program) : LatheProgramMap.Empty;

        OnPropertyChanged(nameof(Program));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(CanRun));
        OnPropertyChanged(nameof(ShowGuide));
        OnPropertyChanged(nameof(Words));
        OnPropertyChanged(nameof(SettingsWords));
        LoadIntoJobCommand.NotifyCanExecuteChanged();

        RefreshWarnings();
        OnPropertyChanged(nameof(WarningText));
        OnPropertyChanged(nameof(HasWarnings));

        ScriptText = outline.Text;
        SyncLines();
    }

    // ── The two views of the program, and the run ───────

    /// <summary>
    /// The line of the Korean script that is current, counted from one (0 for none): where the machine
    /// has got to, or the line the operator picked.
    /// </summary>
    [ObservableProperty]
    private int _scriptLine;

    /// <summary>The line of the program that is current, counted from one (0 for none).</summary>
    [ObservableProperty]
    private int _programLine;

    /// <summary>
    /// How many program lines the current one stands for — the block a script step expands into. What
    /// the program pane highlights, so one click on the script selects the whole cut.
    /// </summary>
    [ObservableProperty]
    private int _programSpan = 1;

    /// <summary>Whether the job is running — what arms the panes' follow, as on the main screen.</summary>
    [ObservableProperty]
    private bool _isJobRunning;

    /// <summary>
    /// Shows where the machine has got to, in both views: the program line the controller reports, and
    /// the script line that asked for it. The shell relays the same line the main screen's listing
    /// follows — worked out from the coordinates the controller reports, not from the lines this app
    /// has had acknowledged (those lead the axes by a planner buffer).
    /// </summary>
    public void ShowMachineLine(int line)
    {
        if (line <= 0)
            return;

        int? scriptLine = _map.ScriptLineFor(line - 1);

        _syncingLines = true;

        try
        {
            ProgramLine = line;
            ScriptLine = scriptLine is int at ? at + 1 : 0;
            ProgramSpan = scriptLine is int step ? _map.GCodeLinesFor(step)?.Count ?? 1 : 1;
        }
        finally
        {
            _syncingLines = false;
        }

        // The machine is on that step, so the cuts the picture shows are the sequence up to it.
        TakeThrough(ScriptLine > 0 ? ScriptLine - 1 : -1);
    }

    /// <summary>
    /// Records that the sequence's steps up to <paramref name="step"/> have been taken off the bar, for
    /// the machine view to draw. A step that cuts nothing takes nothing off, which the view settles.
    /// </summary>
    private void TakeThrough(int step)
    {
        for (int index = _takenThrough + 1; index <= step && index < Sequence.Count; index++)
            Take(Sequence.Steps[index].Step);

        _takenThrough = Math.Max(_takenThrough, step);
    }

    /// <summary>The line the operator picked, in either pane, moves the other.</summary>
    partial void OnScriptLineChanged(int value) => SyncLines(fromScript: true);

    partial void OnProgramLineChanged(int value) => SyncLines(fromScript: false);

    /// <summary>
    /// Lines the two views up: picking a line in one shows what it stands for in the other — the block
    /// of program lines a script step expands into (a chamfer is several passes), or the script line a
    /// program line belongs to.
    /// </summary>
    /// <remarks>
    /// Which side moved matters: a script pick lands on the block's first line, and a program pick
    /// inside a block must <b>not</b> be dragged back to that first line — the operator is reading the
    /// step, and the step is what the pick names. Nothing happens while the console is the one setting
    /// them (the machine's line arrives for both), and a line with no counterpart — a script line that
    /// is a setting, a program line in the preface — leaves the other pane where it is.
    /// </remarks>
    private void SyncLines(bool fromScript = true)
    {
        if (_syncingLines || _map.Steps == 0)
            return;

        _syncingLines = true;

        try
        {
            if (fromScript)
            {
                if (ScriptLine > 0 && _map.GCodeLinesFor(ScriptLine - 1) is LatheStepSpan span)
                {
                    ProgramLine = span.Start + 1;
                    ProgramSpan = span.Count;
                }
            }
            else if (ProgramLine > 0 && _map.ScriptLineFor(ProgramLine - 1) is int scriptLine)
            {
                ScriptLine = scriptLine + 1;
                ProgramSpan = _map.GCodeLinesFor(scriptLine)?.Count ?? 1;
            }
        }
        finally
        {
            _syncingLines = false;
        }
    }

    /// <summary>The runner reports from its streaming task; the UI thread owns what the panes show.</summary>
    private void OnJobStateChanged(object? sender, JobState state) =>
        _dispatcher.Post(() =>
        {
            // A run takes the bar from where it is: the cuts of the run before it were taken off the bar
            // as it was then and are already in the picture. Starting over means this run's steps are
            // taken as the machine reaches them.
            if (state == JobState.Running && !IsJobRunning)
                _takenThrough = -1;

            IsJobRunning = state is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;
        });

    /// <summary>
    /// Takes where the controller says the tool stands, and how far its slides go, into the picture.
    /// </summary>
    /// <remarks>
    /// A stationary machine keeps reporting the same position (four times a second in this app), so a
    /// report that says nothing new is dropped rather than redrawing the picture for nothing. This is the
    /// whole of what jogging does to the view: a jog is a report like any other, so the tool is drawn
    /// where the machine says it is and the picture cannot disagree with the DRO.
    /// </remarks>
    private void OnStateChanged(object? sender, ControllerState report)
    {
        Point6D work = report.ComputedWorkPosition;
        var tool = new LatheTool { Z = work.Z, Diameter = work.X };
        var travel = new LatheTravel(_machine.MaxTravel.X, _machine.MaxTravel.Z);

        // Reports arrive on the link's receive thread; the picture is drawn from the UI thread.
        _dispatcher.Post(() =>
        {
            if (Same(tool, _tool) && travel == _travel)
                return;

            _tool = tool;
            _travel = travel;
            RedrawMachine();
        });
    }

    /// <summary>Whether two tool positions are the same point.</summary>
    private static bool Same(LatheTool a, LatheTool? b) =>
        b is not null && a.Z == b.Z && a.Diameter == b.Diameter;

    /// <summary>The cut the chosen action makes, or facing when it makes none (the drawing is hidden).</summary>
    private LatheOperation Operation => Action switch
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
    private LatheOperation? Cut => Action switch
    {
        LatheStepType.Facing => LatheOperation.Facing,
        LatheStepType.Turning => LatheOperation.Turning,
        LatheStepType.Profiling => LatheOperation.Profiling,
        LatheStepType.Grooving => LatheOperation.Grooving,
        LatheStepType.Boring => LatheOperation.Boring,
        LatheStepType.Threading => LatheOperation.Threading,
        _ => null,
    };

    /// <summary>The parameters the pictures, the settings and the transpiler are given.</summary>
    private LatheParameters Parameters => new()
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

    /// <summary>The settings and the steps as the transpiler and the script see them.</summary>
    private LatheSequence SequenceSnapshot => new()
    {
        Settings = Parameters,
        Steps = Sequence.Steps.Select(line => line.Step).ToList(),
    };

    /// <summary>The sequence transpiled on its own, for the whole-sequence run and the load.</summary>
    private LatheProgram SnapshotProgram => _transpiler.Transpile(SequenceSnapshot);

    /// <summary>
    /// Writes the settings the script gave back onto the console's own boxes, so the next button press
    /// uses them.
    /// </summary>
    private void ApplySettings(LatheParameters settings)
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

    /// <summary>What the loaded program is called, so the job bar names what the console made.</summary>
    private string ProgramName(string what) => $"{Text("Menu_LatheWizards", "Lathe wizard")} · {what}";

    /// <summary>The reason a program was refused, in the operator's own language.</summary>
    private string Reason(LatheError error) => error switch
    {
        LatheError.NoMaterialToRemove =>
            Text("Lathe_NoMaterial", "The finished size is not inside the material: nothing would come off."),
        LatheError.ToolDoesNotFit =>
            Text("Lathe_ToolDoesNotFit", "The tool is wider than the groove: it would take the walls with it."),
        _ => Text("Lathe_InvalidDimensions", "Every size, feed and step has to be greater than zero."),
    };

    /// <summary>The reason a script line could not be read, in the operator's own language.</summary>
    private string ScriptReason(LatheScriptError error) => error switch
    {
        LatheScriptError.UnknownStep =>
            Text("Lathe_ScriptUnknownStep", "that is not a step this console knows."),
        LatheScriptError.UnknownSetting =>
            Text("Lathe_ScriptUnknownSetting", "that is not a setting this console knows."),
        LatheScriptError.MissingValue =>
            Text("Lathe_ScriptMissingValue", "a value the step reads is missing."),
        _ => Text("Lathe_ScriptBadNumber", "that is not a number."),
    };

    /// <summary>
    /// The boxes, each wrapping the parameter it edits. Built once, so a box the operator is typing in
    /// survives the action being changed and the drawing being rebuilt.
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

    /// <summary>
    /// A UI string in the operator's language. The console's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — falling back to
    /// English where no UI framework registered a service.
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
