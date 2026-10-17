/*
 * LatheRunViewModel.cs - part of ioSender UI library
 *
 * The console's presses that send a program: the action now, the whole sequence, and the two ways of
 * handing a program to the main screen.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// What the console's run presses do: take the action now, run the sequence, or load a program and hand
/// the operator to the screen that runs it.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is streamed here. Every press hands its program to the one place in the app that streams
/// lines (<see cref="IJobRunner"/>), so it keeps the sender's flow control, the progress and the stop.
/// <b>지금 실행</b> and <b>전체 실행</b> also start it, which is what "interactive" means — the operator
/// pressed a button and meant it; <b>작업에 적재</b> and <b>메인으로 내보내기</b> only load, for running
/// from the main screen's own cycle start.
/// </para>
/// <para>
/// Loading rather than running is the wizard's own contract: the console is where a program is
/// <em>made</em>, the main screen is where it is <em>run</em>. A press next to a number must not start
/// the machine — the operator starts it from the one cycle-start control the shell has.
/// </para>
/// <para>
/// A refused program cuts nothing, so a run that the controller does not take is not recorded on the
/// bar: a step is handed back (<see cref="Ran"/>) only when it actually ran.
/// </para>
/// </remarks>
public partial class LatheRunViewModel : ObservableObject
{
    private readonly LatheSequenceViewModel _sequence;
    private readonly LathePaletteViewModel _palette;
    private readonly ILatheTranspiler _transpiler;
    private readonly IJobRunner _jobs;
    private readonly IShellNavigation? _navigation;
    private readonly ILocalizationService? _localization;

    /// <summary>Builds the presses on the console's palette, its sequence and the job that runs them.</summary>
    /// <param name="sequence">The sequence a whole run sends.</param>
    /// <param name="palette">The action a single run takes, and the numbers it is made of.</param>
    /// <param name="transpiler">The CAM that turns a sequence into GCode.</param>
    /// <param name="jobs">The one place in the app that streams lines.</param>
    /// <param name="navigation">How the console asks the shell for the main screen.</param>
    /// <param name="localization">The operator's language, or none before a view has registered one.</param>
    public LatheRunViewModel(LatheSequenceViewModel sequence, LathePaletteViewModel palette,
                             ILatheTranspiler transpiler, IJobRunner jobs,
                             IShellNavigation? navigation = null, ILocalizationService? localization = null)
    {
        _sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));
        _palette = palette ?? throw new ArgumentNullException(nameof(palette));
        _transpiler = transpiler ?? throw new ArgumentNullException(nameof(transpiler));
        _jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        _navigation = navigation;
        _localization = localization;
    }

    /// <summary>Raised with the line the console should show as what it last did.</summary>
    public event EventHandler<string>? StatusChanged;

    /// <summary>Raised with the step the machine has just run and cut.</summary>
    public event EventHandler<LatheStep>? Ran;

    /// <summary>Whether there is a program to load: an empty or refused sequence has nothing to send.</summary>
    public bool CanLoad => _sequence.CanRun;

    /// <summary>
    /// Take the action now: the step is transpiled on its own and run through the job, without joining
    /// the sequence. This is what makes the console a semi-automatic mode — the operator pressed the
    /// button and meant it.
    /// </summary>
    /// <remarks>
    /// The step does not join the sequence: an action tried on the spot is not part of the program. It
    /// is recorded on the bar only when the run is actually taken, so a refused or failed run leaves the
    /// picture as it was.
    /// </remarks>
    [RelayCommand]
    private async Task RunNowAsync()
    {
        if (Busy())
            return;

        if (_palette.TryBuild() is not LatheStep step)
            return;

        if (Program(step) is not LatheProgram program)
            return;

        if (await LoadAndStartAsync(program, ProgramName(_palette.ActionName)))
            Ran?.Invoke(this, step);
    }

    /// <summary>
    /// Send the action to the main screen: its own program — one step — is loaded into the job, and the
    /// shell is asked for the main screen, where the operator reviews it and starts it with cycle start.
    /// </summary>
    /// <remarks>
    /// The export does not join the sequence either: it sends the one action that is on screen, so it can
    /// be tried without disturbing what was built up.
    /// </remarks>
    [RelayCommand]
    private void ExportToMain()
    {
        if (_palette.TryBuild() is not LatheStep step)
            return;

        if (Program(step) is not LatheProgram program)
            return;

        string name = ProgramName(_palette.ActionName);

        _jobs.LoadProgram(program.Lines, name);
        Say(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ExportedFormat",
                "'{0}' is loaded into the job — press Cycle Start on the main screen to run it."),
            name));

        _navigation?.ShowMainScreen();
    }

    /// <summary>Run the whole sequence: the program the buttons built, loaded and started together.</summary>
    [RelayCommand]
    private async Task RunAllAsync()
    {
        if (Busy())
            return;

        if (!_sequence.CanRun)
        {
            Say(_sequence.Error.Length > 0 ? _sequence.Error : Text("Lathe_NothingToRun", "The sequence is empty."));
            return;
        }

        await LoadAndStartAsync(_transpiler.Transpile(_sequence.Snapshot),
            ProgramName(Text("Lathe_Sequence", "Sequence")));
    }

    /// <summary>
    /// Load the sequence into the job without starting it, and show the screen that runs it: how a
    /// generated program is reviewed and started exactly the way a file is.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private void LoadIntoJob()
    {
        if (!_sequence.CanRun)
            return;

        LatheSequence snapshot = _sequence.Snapshot;
        string name = ProgramName(Text("Lathe_Sequence", "Sequence"));

        _jobs.LoadProgram(snapshot.Steps.Count == 0 ? [] : _transpiler.Transpile(snapshot).Lines, name);

        Say(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_LoadedFormat",
                "'{0}' is loaded into the job. Press Cycle Start on the main screen to run it."), name));

        _navigation?.ShowMainScreen();
    }

    /// <summary>The sequence changed, so the load press lights up or goes dark with it.</summary>
    public void RefreshCommands() => LoadIntoJobCommand.NotifyCanExecuteChanged();

    /// <summary>
    /// Says that a program is already running, and whether it was — nothing is started over a run in
    /// progress: the machine is the one that would have to be stopped first.
    /// </summary>
    private bool Busy()
    {
        if (_jobs.State != JobState.Running)
            return false;

        Say(Text("Lathe_Busy", "A program is running — stop it before starting another."));
        return true;
    }

    /// <summary>The program one action makes, or <c>null</c> with the reason it was refused.</summary>
    private LatheProgram? Program(LatheStep step)
    {
        LatheProgram program = _transpiler.Transpile(
            new LatheSequence { Settings = _palette.Parameters, Steps = [step] });

        if (program.IsValid)
            return program;

        Say(Reason(program.Error));
        return null;
    }

    /// <summary>
    /// Loads a program and starts it, staying on the console so the next button is at hand. Returns
    /// whether it ran: a program the controller refused cut nothing.
    /// </summary>
    private async Task<bool> LoadAndStartAsync(LatheProgram program, string name)
    {
        _jobs.LoadProgram(program.Lines, name);
        Say(string.Format(CultureInfo.CurrentCulture, Text("Lathe_RunningFormat", "'{0}' is running."), name));

        try
        {
            await _jobs.StartAsync();
            Say(string.Format(CultureInfo.CurrentCulture, Text("Lathe_DoneFormat", "'{0}' is done."), name));
            return true;
        }
        catch (Exception ex)
        {
            Say(ex.Message);
            return false;
        }
    }

    /// <summary>The reason a program was refused, in the operator's own language.</summary>
    private string Reason(LatheError error) => error switch
    {
        LatheError.NoMaterialToRemove =>
            Text("Lathe_NoMaterial", "The finished size is not inside the material: nothing would come off."),
        LatheError.ToolDoesNotFit =>
            Text("Lathe_ToolDoesNotFit", "The tool is wider than the groove: it would take the walls with it."),
        _ => Text("Lathe_InvalidDimensions", "Every size, feed and step has to be greater than zero."),
    };

    /// <summary>What the loaded program is called, so the job bar names what the console made.</summary>
    private string ProgramName(string what) => LatheNames.Program(_localization, what);

    /// <summary>Says what the console last did, in the one line the operator reads.</summary>
    private void Say(string text) => StatusChanged?.Invoke(this, text);

    /// <summary>
    /// A UI string in the operator's language. The console's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — falling back to
    /// English where no UI framework registered a service.
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
