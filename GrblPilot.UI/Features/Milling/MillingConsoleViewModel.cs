/*
 * MillingConsoleViewModel.cs - part of ioSender UI library
 *
 * The milling console's talk: eight steps, one question at a time, and the two moves it sends — the
 * air run above the stock and the cut itself.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Milling;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The console the operator talks to: one question at a time, the answer read back, and nothing moves
/// before the air run says it can.
/// </summary>
/// <remarks>
/// <para>
/// The conversation is the screen (<c>agent/specs/milling-wizard.md</c> §4): ①소재 ②공구 ③원점 ④모양
/// ⑤깊이·이송 ⑥헛돌리기 ⑦절삭 ⑧마무리. <see cref="Question"/> is what is being asked now,
/// <see cref="Choices"/> are the big words the operator presses, and <see cref="AnswerAsync"/> is what a
/// press does — a scenario can drive the whole session with those three, without a view.
/// </para>
/// <para>
/// The console owns the step and nothing else: the job under construction is
/// <see cref="MillingConsoleSetup"/>, the zero is <see cref="MillingOriginViewModel"/>, the two runs are
/// <see cref="MillingConsoleRun"/>, and the words on offer are <see cref="MillingConsoleMenu"/>. What is
/// here is the sequence — which question follows which answer, and what "되돌리기" does.
/// </para>
/// </remarks>
public partial class MillingConsoleViewModel : ObservableObject
{
    private readonly MillingConsoleMachine _machine;
    private readonly MillingConsoleSetup _setup;
    private readonly MillingConsoleRun _run;
    private readonly MillingWorkflow _workflow;
    private readonly IMillingPreviewBuilder _previews;
    private readonly IMillingLibrary _library;
    private readonly IUiDispatcher _dispatcher;
    private readonly double _airRunHeight;

    /// <summary>Whether this job has been run above the stock; the cut gate reads it.</summary>
    private bool _airRunDone;

    /// <summary>Whether the operator said the spindle is running (the manual policy's confirmation).</summary>
    private bool _spindleConfirmed;

    private MillingPreview _preview = MillingPreview.Invalid();

    /// <summary>
    /// Builds the console. The advisor, the CAM and the narrator are Core's; the job runner is the one
    /// place lines are streamed; the machine state is where the travel and the tool's place are read.
    /// </summary>
    public MillingConsoleViewModel(MillingAdvisor advisor, IMillingProgramGenerator generator,
                                   IMillingPreviewBuilder previews, IMillingNarrator narrator,
                                   IMillingLibrary library, IJobRunner jobs, IControllerProtocol controller,
                                   IMachineState machine, IAppConfigService? config = null,
                                   IUiDispatcher? dispatcher = null)
    {
        ArgumentNullException.ThrowIfNull(advisor);
        ArgumentNullException.ThrowIfNull(generator);
        ArgumentNullException.ThrowIfNull(previews);
        ArgumentNullException.ThrowIfNull(narrator);
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(jobs);
        ArgumentNullException.ThrowIfNull(controller);
        ArgumentNullException.ThrowIfNull(machine);

        _previews = previews;
        _library = library;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _airRunHeight = Math.Max(0, config?.GetDouble("Milling", "AirRunHeight", MillingAirRun.DefaultHeight)
                                    ?? MillingAirRun.DefaultHeight);

        _machine = new MillingConsoleMachine(controller, machine, jobs);
        _workflow = new MillingWorkflow(advisor, generator, SpindleControl(config));
        var origin = new MillingOriginViewModel(_machine, _airRunHeight);

        _setup = new MillingConsoleSetup(_workflow, origin, library, narrator);
        _run = new MillingConsoleRun(_machine, generator, narrator, _airRunHeight, Context);

        _setup.Said += (_, text) => _dispatcher.Post(() => Say(text));
        _run.Said += (_, text) => _dispatcher.Post(() => Say(text));
        _run.Changed += (_, _) => _dispatcher.Post(NotifyRun);
        _run.Finished += (_, outcome) => _dispatcher.Post(() => Ended(outcome));

        Pad = new MillingConsolePadViewModel(this);
        Ask(MillingPrompt.Stock);
    }

    // ── The conversation ────────────────────────────────

    /// <summary>Every line said so far, oldest first.</summary>
    public ObservableCollection<MillingChatLine> Lines { get; } = [];

    /// <summary>The question pending now, or the run's progress once it is moving.</summary>
    public string Question => State is MillingConsoleState.AirRun or MillingConsoleState.Cutting
            or MillingConsoleState.Paused
        ? Progress
        : MillingConsoleMenu.Question(Prompt, _workflow, _airRunDone, _airRunHeight, _setup.ReadBack);

    /// <summary>The big words the operator can press right now; nothing else is taken.</summary>
    public IReadOnlyList<MillingChoice> Choices => State is MillingConsoleState.Waiting or MillingConsoleState.Error
        ? MillingConsoleMenu.Choices(Prompt, _workflow, _library, _airRunDone, _spindleConfirmed)
        : MillingConsoleMenu.RunChoices(State);

    /// <summary>The eight steps' names, for the band above the talk.</summary>
    public IReadOnlyList<string> StepNames => MillingConsoleSpeech.Band;

    /// <summary>Which of the eight steps is in progress, from zero.</summary>
    public int StepIndex => (int)Step;

    /// <summary>The step the console is on.</summary>
    public MillingConsoleStep Step => Prompt switch
    {
        MillingPrompt.Stock => MillingConsoleStep.Stock,
        MillingPrompt.Tool => MillingConsoleStep.Tool,
        MillingPrompt.Origin or MillingPrompt.OriginZ => MillingConsoleStep.Origin,
        MillingPrompt.Shape or MillingPrompt.ShapeReview => MillingConsoleStep.Shape,
        MillingPrompt.Material or MillingPrompt.Advice => MillingConsoleStep.CutSettings,
        MillingPrompt.AirRun => MillingConsoleStep.AirRun,
        MillingPrompt.CutConfirm or MillingPrompt.Cutting or MillingPrompt.Paused => MillingConsoleStep.Cut,
        _ => MillingConsoleStep.Finish,
    };

    /// <summary>The exact question pending, inside its step.</summary>
    [ObservableProperty]
    private MillingPrompt _prompt = MillingPrompt.Stock;

    /// <summary>The size the "10mm씩 / 1mm씩" buttons move by, in millimetres.</summary>
    [ObservableProperty]
    private double _jogStep = 10;

    /// <summary>What the machine is doing — the band's colour, word and icon.</summary>
    public MillingConsoleState State => _run.State;

    /// <summary>The run in flight, for a scenario that waits for the machine to finish. Null when idle.</summary>
    public Task? ActiveRun => _run.Active;

    // ── What has been answered ──────────────────────────

    /// <summary>The job as it stands: the stock and the operations accepted so far.</summary>
    public MillingJob Job => _workflow.Job;

    /// <summary>The stock the operator measured.</summary>
    public MillingStock Stock => _workflow.Stock;

    /// <summary>The cutter in the spindle.</summary>
    public MillingTool Tool => _workflow.Tool;

    /// <summary>The material the last recommendation was for.</summary>
    public MillingMaterial Material => _workflow.Material;

    /// <summary>Which axes of the work zero are set.</summary>
    public MillingOriginState Origin => _setup.Origin.State;

    /// <summary>Whether the job has been traced above the stock.</summary>
    public bool AirRunDone => _airRunDone;

    /// <summary>The cumulative picture of the job, for the drawing column (t4).</summary>
    public MillingPreview Preview => _preview;

    /// <summary>The cut's progress, or the air run's, in one line.</summary>
    public string Progress => _run.Progress;

    /// <summary>The numbers the operation being set up will be cut with — what the keypad starts from.</summary>
    public MillingParameters? Parameters => _workflow.Parameters;

    /// <summary>The keys the operator presses: answers, numbers, jog keys, the band and the stop.</summary>
    public MillingConsolePadViewModel Pad { get; }

    // ── Pressing an answer ──────────────────────────────

    /// <summary>
    /// Takes one press: the answer key is read against the choices on offer, said back as the operator's
    /// line, and acted on. A key that is not on offer is ignored — a step can never take an answer meant
    /// for another.
    /// </summary>
    /// <param name="key">The key of the pressed answer (see <see cref="Choices"/>).</param>
    /// <param name="ct">Cancels the command the answer sends.</param>
    public async Task AnswerAsync(string key, CancellationToken ct = default)
    {
        MillingChoice? choice = Choices.FirstOrDefault(candidate => candidate.Key == key);

        if (choice is null)
            return;

        Record(choice.Label);
        _run.ClearError();

        if (key is "jog:10" or "jog:1")
        {
            JogStep = key == "jog:10" ? 10 : 1;
            Say(key == "jog:10" ? MillingConsoleSpeech.JogCoarse : MillingConsoleSpeech.JogFine);
            return;
        }

        // Pause, carry on and stop are the run's own controls and are read wherever the run is.
        if (key is "cut:pause" or "cut:resume" or "cut:stop")
        {
            await RunControlAsync(key, ct);
            return;
        }

        switch (Prompt)
        {
            case MillingPrompt.AirRun:
                ChooseAirRun(key);
                return;

            case MillingPrompt.CutConfirm:
                ChooseCut(key);
                return;

            case MillingPrompt.Finish:
                ChooseFinish(key);
                return;

            default:
                await TakeSetupAsync(key, ct);
                return;
        }
    }

    /// <summary>An answer to one of the first five steps: the setup decides, the console asks next.</summary>
    private async Task TakeSetupAsync(string key, CancellationToken ct)
    {
        MillingPrompt? next = await _setup.TakeAsync(Prompt, key, ct).ConfigureAwait(true);

        ApplyInvalidation();
        NotifyAnswered();

        if (next is not MillingPrompt prompt)
            return;

        if (prompt == MillingPrompt.AirRun)
            RefreshPreview();

        Ask(prompt);
    }

    /// <summary>Records a stock the operator typed on the keypad (the "직접 넣기" answer).</summary>
    /// <param name="width">Size along X, in millimetres.</param>
    /// <param name="height">Size along Y, in millimetres.</param>
    /// <param name="thickness">Size along Z, in millimetres.</param>
    public void EnterStock(double width, double height, double thickness)
    {
        if (Prompt != MillingPrompt.Stock)
            return;

        if (_setup.EnterStock(width, height, thickness) is MillingPrompt prompt)
        {
            NotifyAnswered();
            Ask(prompt);
        }
    }

    /// <summary>Records a cutter the operator described with numbers (a diameter not on the palette).</summary>
    /// <param name="diameter">Diameter of the cutting part, in millimetres.</param>
    public void EnterTool(double diameter)
    {
        if (Prompt != MillingPrompt.Tool)
            return;

        if (_setup.EnterTool(diameter) is MillingPrompt prompt)
        {
            NotifyAnswered();
            Ask(prompt);
        }
    }

    /// <summary>Sets the depth the operator entered, while the recommendation is on screen.</summary>
    /// <param name="depth">Depth below the stock's top, in millimetres.</param>
    public void EnterDepth(double depth)
    {
        if (Prompt != MillingPrompt.Advice)
            return;

        if (_setup.EnterDepth(depth) is MillingPrompt prompt)
        {
            NotifyAnswered();
            Ask(prompt);
        }
    }

    /// <summary>Sets the cutting feed the operator entered, while the recommendation is on screen.</summary>
    /// <param name="feed">Feed in millimetres per minute.</param>
    public void EnterFeed(double feed)
    {
        if (Prompt != MillingPrompt.Advice)
            return;

        if (_setup.EnterFeed(feed) is MillingPrompt prompt)
        {
            NotifyAnswered();
            Ask(prompt);
        }
    }

    /// <summary>Moves one axis by the step the operator chose — the pad beside ③.</summary>
    /// <param name="axis">The axis letter: X, Y or Z.</param>
    /// <param name="positive">Direction along the axis.</param>
    /// <param name="ct">Cancels the jog.</param>
    public async Task JogAsync(char axis, bool positive, CancellationToken ct = default)
    {
        if (Prompt is not (MillingPrompt.Origin or MillingPrompt.OriginZ))
        {
            Say(MillingConsoleSpeech.JogNotHere);
            return;
        }

        try
        {
            await _setup.Origin.JogAsync(axis, positive ? JogStep : -JogStep, ct).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Say(ex.Message);
        }
    }

    /// <summary>Chooses how far the jog keys move: the 0.1 to 10mm keys beside ③.</summary>
    /// <param name="millimetres">The distance in millimetres.</param>
    public void SetJogStep(double millimetres)
    {
        if (millimetres <= 0)
            return;

        JogStep = millimetres;
        Say(MillingConsoleSpeech.JogStepSay(millimetres));
    }

    /// <summary>
    /// The big red key: the run stops where it stands whichever question is on screen. Nothing is
    /// running most of the time, and then the console says so rather than pretending to have stopped.
    /// </summary>
    /// <param name="ct">Cancels the stop command.</param>
    public async Task EmergencyStopAsync(CancellationToken ct = default)
    {
        if (!_run.IsRunning)
        {
            Say(MillingConsoleSpeech.NotRunning);
            return;
        }

        await _run.StopAsync(ct).ConfigureAwait(true);
    }

    // ── ⑥ Air run ───────────────────────────────────────

    private void ChooseAirRun(string key)
    {
        if (key == "air-run:skip")
        {
            Say(MillingConsoleSpeech.AirRunSkipped);
            Ask(MillingPrompt.CutConfirm);
            return;
        }

        // The gate, the lifted program and the run are the run's own business; a refusal has been said.
        _run.TryStartAirRun(_workflow.Job);
    }

    // ── ⑦ Cut ───────────────────────────────────────────

    private void ChooseCut(string key)
    {
        switch (key)
        {
            case "spindle:on":
                _spindleConfirmed = true;
                Say(MillingConsoleSpeech.CutQuestion);

                // The key that said it has been answered: it must leave the board, or the screen keeps
                // asking a question the operator has already pressed.
                OnPropertyChanged(nameof(Choices));
                return;

            case "cut:cancel":
                Say(MillingConsoleSpeech.CutCancelled);
                Ask(MillingPrompt.AirRun);
                return;

            case "cut:start":
                break;

            default:
                return;
        }

        string name = _workflow.Last is MillingOperationSpec last
            ? MillingConsoleSpeech.ShapeName(last.Operation)
            : MillingConsoleSpeech.StepName(MillingConsoleStep.Cut);

        Prompt = MillingPrompt.Cutting;

        if (!_run.TryStartCut(_workflow.Job, $"밀링 콘솔 · {name}"))
            Prompt = MillingPrompt.CutConfirm;
    }

    private Task RunControlAsync(string key, CancellationToken ct) => key switch
    {
        "cut:pause" => _run.PauseAsync(ct),
        "cut:resume" => _run.ResumeAsync(ct),
        _ => _run.StopAsync(ct),
    };

    /// <summary>What a finished run means to the conversation: on to the cut, or on to measuring it.</summary>
    private void Ended(MillingRunOutcome outcome)
    {
        switch (outcome)
        {
            case MillingRunOutcome.AirRunDone:
                _airRunDone = true;
                OnPropertyChanged(nameof(AirRunDone));
                Ask(MillingPrompt.CutConfirm);
                return;

            case MillingRunOutcome.CutDone:
                Ask(MillingPrompt.Finish);
                return;

            case MillingRunOutcome.AirRunFailed or MillingRunOutcome.AirRunStopped:
                Ask(MillingPrompt.AirRun);
                return;

            default:
                Ask(MillingPrompt.CutConfirm);
                return;
        }
    }

    // ── ⑧ Finish ────────────────────────────────────────

    private void ChooseFinish(string key)
    {
        switch (key)
        {
            case "finish:more":
                Say(MillingConsoleSpeech.MoreSay);
                Ask(MillingPrompt.Shape);
                return;

            case "finish:again":
                if (!_workflow.Repeat())
                    return;

                RefreshPreview();
                NotifyAnswered();
                Say(MillingConsoleSpeech.AgainSay);
                Ask(MillingPrompt.AirRun);
                return;

            case "finish:done":
                Say(MillingConsoleSpeech.FinishSummary(_workflow.Job, _setup.Origin.State));
                Prompt = MillingPrompt.Done;
                return;
        }
    }

    // ── Stepping back ───────────────────────────────────

    /// <summary>Whether there is a step to take back — false while the machine is moving.</summary>
    public bool CanUndo => !_run.IsRunning && Prompt != MillingPrompt.Done;

    /// <summary>
    /// Takes one prompt back. The setup answers for ①–⑤; the console answers for ⑥–⑧, where the operation
    /// has already joined the job and has to come back out. Going back past the recommendation makes the
    /// air run be done again; the zero itself stays where the operator set it unless ③ is taken back.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (_run.IsRunning)
        {
            Say(MillingConsoleSpeech.UndoWhileRunning);
            return;
        }

        if (_setup.StepBack(Prompt) is MillingPrompt back)
        {
            ApplyInvalidation();
            NotifyAnswered();
            Ask(back);
            return;
        }

        if (Prompt == MillingPrompt.AirRun)
        {
            _workflow.Unwind();
            _airRunDone = false;
            OnPropertyChanged(nameof(AirRunDone));
            RefreshPreview();
            Say(MillingConsoleSpeech.Undone(MillingConsoleSpeech.StepName(MillingConsoleStep.CutSettings))
                + MillingConsoleSpeech.AirRunInvalidated);
            Ask(MillingPrompt.Advice);
            return;
        }

        if (Prompt is MillingPrompt.CutConfirm or MillingPrompt.Finish or MillingPrompt.Done)
        {
            Say(MillingConsoleSpeech.Undone(MillingConsoleSpeech.StepName(MillingConsoleStep.AirRun)));
            Ask(MillingPrompt.AirRun);
        }
    }

    // ── The machine, the picture and the words ──────────

    /// <summary>The setup and the machine at this moment — what the safety checks read.</summary>
    private MillingSafetyContext Context() => new()
    {
        Job = _workflow.Job,
        Travel = _machine.Travel,
        Origin = _setup.Origin.State,
        WorkZero = _setup.Origin.WorkZero,
        Current = _machine.Current,
        AirRunDone = _airRunDone,
        SpindleOn = _spindleConfirmed,
        MountedTool = _workflow.Tool,
    };

    /// <summary>Asks a question: the prompt moves and the console says the question in the operator's words.</summary>
    private void Ask(MillingPrompt prompt)
    {
        Prompt = prompt;
        Say(MillingConsoleMenu.Question(prompt, _workflow, _airRunDone, _airRunHeight, _setup.ReadBack));
    }

    /// <summary>A zero or an operation taken back makes an earlier air run no longer count.</summary>
    private void ApplyInvalidation()
    {
        if (!_setup.TakeInvalidation())
            return;

        _airRunDone = false;
        OnPropertyChanged(nameof(AirRunDone));
    }

    private void NotifyRun()
    {
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(Question));
        OnPropertyChanged(nameof(Choices));
        OnPropertyChanged(nameof(CanUndo));
        UndoCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Rebuilds the picture of the job as it stands, and tells the panel to draw it.</summary>
    private void RefreshPreview()
    {
        _preview = _workflow.Job.Operations.Count > 0 ? _previews.Build(_workflow.Job) : MillingPreview.Invalid();
        OnPropertyChanged(nameof(Preview));
    }

    /// <summary>
    /// The answers changed: everything the panels read from the setup is told. The stock, the cutter and
    /// the zero are plain properties of the conversation, and the picture beside the talk is bound to
    /// them — without this it kept drawing the stock the console opened with.
    /// </summary>
    private void NotifyAnswered()
    {
        OnPropertyChanged(nameof(Stock));
        OnPropertyChanged(nameof(Tool));
        OnPropertyChanged(nameof(Material));
        OnPropertyChanged(nameof(Origin));
        OnPropertyChanged(nameof(Job));
        OnPropertyChanged(nameof(Parameters));
    }

    /// <summary>Records a line the operator said — the label of the answer they pressed.</summary>
    private void Record(string text) =>
        Lines.Add(new MillingChatLine { Text = text, IsOperator = true });

    /// <summary>Adds the console's own line.</summary>
    private void Say(string text)
    {
        Lines.Add(new MillingChatLine { Text = text });
        OnPropertyChanged(nameof(Question));
    }

    /// <summary>Who starts the spindle: the operator unless the settings say the program may.</summary>
    private static MillingSpindleControl SpindleControl(IAppConfigService? config)
    {
        string policy = config?.GetString("Milling", "SpindleControl", nameof(MillingSpindleControl.Manual))
                        ?? nameof(MillingSpindleControl.Manual);

        return Enum.TryParse(policy, ignoreCase: true, out MillingSpindleControl parsed)
            ? parsed
            : MillingSpindleControl.Manual;
    }

    /// <summary>The prompt changed: the question, the words on offer and the band all follow.</summary>
    partial void OnPromptChanged(MillingPrompt value)
    {
        OnPropertyChanged(nameof(Step));
        OnPropertyChanged(nameof(StepIndex));
        OnPropertyChanged(nameof(Question));
        OnPropertyChanged(nameof(Choices));
        OnPropertyChanged(nameof(CanUndo));
        UndoCommand.NotifyCanExecuteChanged();
    }
}
