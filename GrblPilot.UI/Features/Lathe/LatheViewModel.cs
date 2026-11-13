/*
 * LatheViewModel.cs - part of ioSender UI library
 *
 * The lathe console: what the view binds to. The action, the numbers, the machine, the script and the
 * presses are parts of their own, and this is what holds them together.
 *
 * v0.02 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The lathe console — the wizard's CAM behind buttons, driven the way the machine is driven by hand:
/// the action the operator is about to take, the numbers it reads, the sequence the presses build, the
/// programme that sequence transpiles to, and the machine doing the job.
/// </summary>
/// <remarks>
/// <para>
/// This is the console's surface, not its machinery. Each concern is a ViewModel of its own — the
/// numbers (<see cref="LatheParametersViewModel"/>), the palette
/// (<see cref="LathePaletteViewModel"/>), the machine view (<see cref="LatheMachineViewModel"/>), the
/// Korean script and its panes (<see cref="LatheScriptViewModel"/>), the presses that send a program
/// (<see cref="LatheRunViewModel"/>) — and this class holds them together, binds them to one another,
/// and owns what is the console's alone: the one line it says about itself (<see cref="Status"/>), the
/// sentence the action on screen would mean (<see cref="Echo"/>), what the sequence would run into
/// (<see cref="WarningText"/>), and the job it keeps between sessions.
/// </para>
/// <para>
/// The operator picks an action and presses <b>지금 실행</b> to take it now or <b>시퀀스에 추가</b> to
/// stack it up for later. Either way the action becomes a step (<see cref="LatheStep"/>) and the steps
/// become a program through the transpiler (<see cref="ILatheTranspiler"/>) — the operator never types
/// a G-word.
/// </para>
/// <para>
/// The picture and the program are rebuilt as the numbers change, exactly as the wizard did, because
/// the promise is the wizard's: what is on screen is what will run. A machining action shows the cut
/// the wizard would draw; a move, the spindle, a pause or a note carries no drawing.
/// </para>
/// <para>
/// Nothing is streamed here either: a part that runs a program hands it to the one place in the app
/// that streams lines (<see cref="IJobRunner"/>). <b>지금 실행</b> and <b>전체 실행</b> also start it,
/// which is what "interactive" means — the operator pressed a button and meant it; <b>작업에 적재</b>
/// only loads, for running from the main screen's own cycle start.
/// </para>
/// </remarks>
public partial class LatheViewModel : ObservableObject
{
    private readonly ILatheNarrator _narrator;
    private readonly ILatheValidator _validator;
    private readonly IJobRunner _jobs;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILocalizationService? _localization;
    private readonly LatheJobStore _store;
    private readonly LatheWarningText _warningText;

    /// <summary>
    /// Builds the console on its parts, the wizard's CAM, the job it hands programs to and the store it
    /// keeps the last job in.
    /// </summary>
    public LatheViewModel(LatheSequenceViewModel sequence, LatheConversationViewModel conversation,
                          LatheParametersViewModel numbers, LathePaletteViewModel palette,
                          LatheMachineViewModel machine, LatheScriptViewModel script, LatheRunViewModel run,
                          ILatheNarrator narrator, ILatheValidator validator, IJobRunner jobs,
                          ILatheScript scriptFormat, IAppConfigService? config = null,
                          ILocalizationService? localization = null, IUiDispatcher? dispatcher = null)
    {
        Sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));
        Conversation = conversation ?? throw new ArgumentNullException(nameof(conversation));
        Numbers = numbers ?? throw new ArgumentNullException(nameof(numbers));
        Palette = palette ?? throw new ArgumentNullException(nameof(palette));
        Machine = machine ?? throw new ArgumentNullException(nameof(machine));
        Script = script ?? throw new ArgumentNullException(nameof(script));
        Run = run ?? throw new ArgumentNullException(nameof(run));
        _narrator = narrator ?? throw new ArgumentNullException(nameof(narrator));
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _localization = localization;
        _store = new LatheJobStore(config, scriptFormat ?? throw new ArgumentNullException(nameof(scriptFormat)));
        _warningText = new LatheWarningText(localization);

        // What a part did is said in one place — the console's own line — rather than each part growing
        // a status of its own. Only the talk is the conversation's, so a choice made from a table is
        // answered where the operator made it.
        Numbers.StatusChanged += (_, text) => Status = text;
        Palette.StatusChanged += (_, text) => Status = text;
        Machine.StatusChanged += (_, text) => Status = text;
        Script.StatusChanged += (_, text) => Status = text;
        Run.StatusChanged += (_, text) => Status = text;
        Numbers.Announcement += (_, text) => Conversation.Announce(text);

        // The console catches up with what the parts did: a number the action reads redraws the figure
        // (the palette's own doing), and then everything that is written from those numbers is rebuilt.
        Palette.Changed += (_, _) => Rebuild();

        // The machine's picture is measured against what the sequence would run into, so a new bar, a
        // new stroke or a tool that moved is what makes the warnings worth saying again.
        Machine.Changed += (_, _) => RefreshWarnings();

        // A step that actually ran was actually cut: the bar is drawn from what the machine did.
        Run.Ran += (_, step) => Machine.Take(step);

        Sequence.Changed += (_, _) => RefreshFromSequence();

        // The job is kept between sessions as it is built — the steps are what change a job, not the
        // numbers the next cut is tried with, so the list's own change is what writes it out.
        Sequence.Steps.CollectionChanged += (_, _) => Keep();

        // The script and program panes follow the run the way the main screen's listing does, so they
        // need the same signal. The runner reports from its streaming task, so it is marshalled.
        _jobs.StateChanged += OnJobStateChanged;

        Rebuild();
        OfferLastJob();
    }

    /// <summary>The sequence the buttons build, and the list the console shows.</summary>
    public LatheSequenceViewModel Sequence { get; }

    /// <summary>The talk the console has with its operator: a line in, a step added, a sentence back.</summary>
    public LatheConversationViewModel Conversation { get; }

    /// <summary>The numbers every cut and the chosen action are read from.</summary>
    public LatheParametersViewModel Numbers { get; }

    /// <summary>The action on screen: what the next press would do, and the figure of its cut.</summary>
    public LathePaletteViewModel Palette { get; }

    /// <summary>The machine doing the job: the bar, the cuts taken off it, and the tool's place.</summary>
    public LatheMachineViewModel Machine { get; }

    /// <summary>The program as the operator's own Korean text, and the two panes that follow the run.</summary>
    public LatheScriptViewModel Script { get; }

    /// <summary>The presses that send a program: now, the whole sequence, or to the main screen.</summary>
    public LatheRunViewModel Run { get; }

    // ── What the sequence is ────────────────────────────

    /// <summary>The transpiled program the sequence is, one line per row.</summary>
    public string Program => Sequence.Program;

    /// <summary>What the sequence is, in one line.</summary>
    public string Summary => Sequence.Summary;

    /// <summary>Why there is no program, or empty while there is one.</summary>
    public string Error => Sequence.Error;

    /// <summary>Whether there is a sequence to run.</summary>
    public bool CanRun => Sequence.CanRun;

    /// <summary>Whether the console is empty — an empty sequence shows the guide instead of a list.</summary>
    public bool ShowGuide => Sequence.IsEmpty;

    // ── The talk ────────────────────────────────────────

    /// <summary>
    /// The step the action on screen would add, said as a sentence — the console's answer to "이걸
    /// 눌러도 되나", before the press.
    /// </summary>
    public string Echo { get; private set; } = string.Empty;

    /// <summary>The sequence in one line, in the operator's words.</summary>
    public string Words => _narrator.Sequence(Sequence.Snapshot);

    /// <summary>The settings every step shares, in one line.</summary>
    private string SettingsWords => _narrator.Settings(Numbers.Parameters);

    /// <summary>What the sequence would run into, in one line, or empty when it is sound.</summary>
    public string WarningText { get; private set; } = string.Empty;

    /// <summary>Whether the sequence raises anything the operator should hear about.</summary>
    public bool HasWarnings => WarningText.Length > 0;

    /// <summary>What the console last did — the note that tells the operator what happened.</summary>
    [ObservableProperty]
    private string _status = string.Empty;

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

        LatheChatOutcome outcome = Conversation.Submit(said, Numbers.Parameters);

        if (outcome.Material is LatheMaterialPreset material)
        {
            Numbers.ApplyMaterial(material, announce: false);
            return;
        }

        if (outcome.Intent != LatheChatIntent.None)
        {
            Revise(outcome);
            return;
        }

        if (outcome.Step is not LatheStep step)
            return;

        Sequence.Add(step);
        Machine.Take(step);

        // The read-back said what the console heard; this says what it did with it. A step that is not
        // named as added leaves the operator to guess whether the line went into the list.
        Conversation.Announce(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatAddedFormat", "시퀀스 {0}번째 단계로 넣었습니다."), Sequence.Count));

        Status = string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_SaidFormat", "말한 대로 단계를 넣었습니다 — {0}"),
            _narrator.Summary(step, Numbers.Parameters));
    }

    /// <summary>Whether there is a step the console could take back out — a dark 되돌리기 says there is not.</summary>
    public bool CanUndo => !Sequence.IsEmpty;

    /// <summary>
    /// Takes the last step back out on the press alone. It is the act "지워" names, without the typing:
    /// one hand is on the handwheel, and a correction that needs two hands is a correction the operator
    /// skips. The answer says which step went, exactly as the spoken word does.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => ShowRevised(TakeBackLast());

    /// <summary>
    /// Takes a step back out, as the operator said it: the last one, a numbered one, or every one. The
    /// picture is redrawn from the steps that are left and the answer names what went — a console that
    /// stayed silent would leave the operator guessing whether the word was heard.
    /// </summary>
    private void Revise(LatheChatOutcome outcome)
    {
        string nothing = Text("Lathe_ChatNothingToUndo", "지울 단계가 없습니다.");
        string answer;

        switch (outcome.Intent)
        {
            case LatheChatIntent.Undo:
                answer = TakeBackLast();
                break;

            case LatheChatIntent.Remove:
                answer = Remove(outcome.StepNumber, nothing);
                break;

            case LatheChatIntent.Clear:
                answer = Sequence.IsEmpty ? nothing : ClearAll();
                break;

            default:
                return;
        }

        ShowRevised(answer);
    }

    /// <summary>Takes the last step out, and says which one went — the word "지워" and the key share it.</summary>
    private string TakeBackLast()
    {
        LatheStep? undone = Sequence.RemoveLast();

        if (undone is null)
            return Text("Lathe_ChatNothingToUndo", "지울 단계가 없습니다.");

        return Sequence.IsEmpty
            ? Text("Lathe_ChatCleared", "단계를 모두 지웠습니다.")
            : string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_ChatUndoneFormat", "마지막 단계를 지웠습니다 — {0}. {1}단계 남았습니다."),
                _narrator.Summary(undone, Numbers.Parameters), Sequence.Count);
    }

    /// <summary>
    /// Shows what a correction left behind: the bar redrawn from the steps that are left, the answer in
    /// the talk, and the same sentence under it.
    /// </summary>
    private void ShowRevised(string answer)
    {
        Machine.ShowCuts(Sequence.Snapshot.Steps);
        Conversation.Announce(answer);
        Status = answer;
    }

    /// <summary>Takes one numbered step out, and says which one went or that there is no such step.</summary>
    private string Remove(int number, string nothing)
    {
        if (Sequence.IsEmpty)
            return nothing;

        if (Sequence.Remove(number) is not LatheStep removed)
        {
            return string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_ChatNoSuchStepFormat", "시퀀스에 {0}번째 단계가 없습니다 — 1부터 {1}까지입니다."),
                number, Sequence.Count);
        }

        return string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatRemovedFormat", "시퀀스에서 {0}번째 단계를 지웠습니다 — {1}."),
            number, _narrator.Summary(removed, Numbers.Parameters));
    }

    /// <summary>Takes every step out, and says how many of them went.</summary>
    private string ClearAll()
    {
        int count = Sequence.Count;

        Sequence.Clear();

        return string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatClearedFormat", "단계를 모두 지웠습니다 — {0}단계."), count);
    }

    /// <summary>Whether a line asks for the job the console kept from the last session.</summary>
    private static bool IsContinue(string said) =>
        (said.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? said)
        is "이어서" or "계속" or "불러오기" or "지난";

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

        Numbers.Apply(last.Settings);
        Sequence.Replace(last.Steps);

        Conversation.Announce(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatRestoredFormat", "지난 작업을 불러왔습니다 — {0}단계."), last.Steps.Count));
    }

    /// <summary>Keeps the job as it stands, so the next session can be offered it.</summary>
    private void Keep() => _store.Keep(Sequence.Snapshot);

    // ── Keeping the console in step ─────────────────────

    /// <summary>
    /// Rebuilds everything that is written from the numbers on screen: the program the sequence is, the
    /// sentence the action would mean, and what the sequence would run into.
    /// </summary>
    private void Rebuild()
    {
        Status = string.Empty;

        Echo = _narrator.Step(Palette.Build(), Numbers.Parameters);

        // The sequence is what holds the settings every cut shares, so it is told which they are — and
        // says so, which is what re-lines the script and the program up.
        Sequence.SetSettings(Numbers.Parameters);

        OnPropertyChanged(nameof(Echo));
    }

    /// <summary>
    /// What the sequence changed about: the program, the editor that mirrors it, and the map that ties
    /// the two views together — a step is one line of the script and a block of lines of the program.
    /// </summary>
    private void RefreshFromSequence()
    {
        Script.Refresh();

        OnPropertyChanged(nameof(Program));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(CanRun));
        OnPropertyChanged(nameof(ShowGuide));
        OnPropertyChanged(nameof(Words));
        OnPropertyChanged(nameof(SettingsWords));
        OnPropertyChanged(nameof(CanUndo));

        UndoCommand.NotifyCanExecuteChanged();
        Run.RefreshCommands();
        RefreshWarnings();
    }

    /// <summary>
    /// Reads the sequence against the bar and the stroke, in one line the operator can act on: which
    /// step, which axis, and by how much. Nothing is refused — the console says what it sees.
    /// </summary>
    private void RefreshWarnings()
    {
        WarningText = _warningText.Compose(_validator.Check(Sequence.Snapshot, Machine.Travel));

        OnPropertyChanged(nameof(WarningText));
        OnPropertyChanged(nameof(HasWarnings));
    }

    // ── Following the run ───────────────────────────────

    /// <summary>
    /// Shows where the machine has got to, in both views, and takes the cuts it has made off the bar.
    /// The shell relays the same line the main screen's listing follows.
    /// </summary>
    /// <param name="line">The program line the machine is on, counted from one.</param>
    public void ShowMachineLine(int line) =>
        Machine.TakeThrough(Script.ShowMachineLine(line), Sequence.Steps);

    /// <summary>The runner reports from its streaming task; the UI thread owns what the panes show.</summary>
    private void OnJobStateChanged(object? sender, JobState state) =>
        _dispatcher.Post(() =>
        {
            // A run takes the bar from where it is: the cuts of the run before it were taken off the bar
            // as it was then and are already in the picture.
            if (state == JobState.Running && !Script.IsJobRunning)
                Machine.Restart();

            Script.IsJobRunning = state is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;
        });

    /// <summary>
    /// A UI string in the operator's language. The console's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — falling back to
    /// English where no UI framework registered a service.
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
