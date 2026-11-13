/*
 * LatheSequenceViewModel.cs - part of ioSender UI library
 *
 * The console's sequence: the steps the operator pressed, the program they add up to, and the
 * commands that reorder them.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The list the console builds: the steps in the order they are taken, and the GCode the transpiler
/// makes of them.
/// </summary>
/// <remarks>
/// <para>
/// Every change — a step added, removed or moved — rebuilds the program, because the console's promise
/// is the wizard's: what is on screen is what will run. The transpiler is pure and fast, so rebuilding
/// on a button press costs nothing worth batching.
/// </para>
/// <para>
/// The sequence owns one copy of the shared <see cref="LatheParameters"/>, set by the console from its
/// settings fields; the steps carry only what each cut adds on top. It also owns the wording the list
/// shows, so the raw steps stay free of the operator's language.
/// </para>
/// </remarks>
public partial class LatheSequenceViewModel : ObservableObject
{
    private readonly ILatheTranspiler _transpiler;
    private readonly ILocalizationService? _localization;

    private LatheParameters _settings = new();
    private LatheProgram _program = LatheProgram.Valid([], 0, 0);

    /// <summary>Builds the list on the transpiler that turns it into a program.</summary>
    public LatheSequenceViewModel(ILatheTranspiler transpiler, ILocalizationService? localization = null)
    {
        _transpiler = transpiler ?? throw new ArgumentNullException(nameof(transpiler));
        _localization = localization;

        Rebuild();
    }

    /// <summary>Raised after the steps or the program change, so the console can refresh what it shows.</summary>
    public event EventHandler? Changed;

    /// <summary>The steps, in the order they are taken.</summary>
    public ObservableCollection<LatheStepViewModel> Steps { get; } = [];

    /// <summary>How many steps there are.</summary>
    public int Count => Steps.Count;

    /// <summary>Whether there is nothing to run yet.</summary>
    public bool IsEmpty => Steps.Count == 0;

    /// <summary>
    /// The transpiled program itself — its lines <b>and</b> where each step's block is — which is what
    /// the console lines its script up against (<see cref="LatheProgramMap"/>).
    /// </summary>
    public LatheProgram Transpiled => _program;

    /// <summary>The program the steps add up to, one line per row — what the operator reviews.</summary>
    public string Program => _program.Lines.Count > 0
        ? string.Join(Environment.NewLine, _program.Lines)
        : Text("Lathe_SequenceEmpty", "Nothing to run yet — press a button to add a step.");

    /// <summary>What the sequence is, in one line: how many steps, how many lines of GCode.</summary>
    public string Summary => Steps.Count == 0
        ? string.Empty
        : string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_SequenceFormat", "Steps {0} · lines of GCode {1}"),
            Steps.Count, _program.Lines.Count);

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

    /// <summary>Whether there is a program to run: an empty or refused sequence has nothing to send.</summary>
    public bool CanRun => Steps.Count > 0 && _program.IsValid;

    /// <summary>The settings every step shares, as the console last set them.</summary>
    public LatheParameters Settings => _settings;

    /// <summary>
    /// The list as the transpiler, the script and the validator see it: the settings every step shares
    /// and the steps in their order. Taken afresh on each read, because the steps are held as the rows
    /// the list shows and what anything else wants is the steps themselves.
    /// </summary>
    public LatheSequence Snapshot => new()
    {
        Settings = _settings,
        Steps = Steps.Select(line => line.Step).ToList(),
    };

    // ── Building the list ───────────────────────────────

    /// <summary>Sets the settings every step shares and rebuilds the program from them.</summary>
    public void SetSettings(LatheParameters settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        Rebuild();
    }

    /// <summary>Puts a step at the end of the sequence.</summary>
    public void Add(LatheStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        Steps.Add(new LatheStepViewModel(step));
        Rebuild();
    }

    /// <summary>Replaces the whole list — what loading a script does.</summary>
    public void Replace(IEnumerable<LatheStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);

        Steps.Clear();

        foreach (LatheStep step in steps)
            Steps.Add(new LatheStepViewModel(step));

        Rebuild();
    }

    /// <summary>
    /// Changes one step for another, in the place the first one stands: what editing a step does. The
    /// row keeps its number and its place — the operator fixed a step, they did not move it.
    /// </summary>
    public void Replace(LatheStepViewModel? target, LatheStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (target is null)
            return;

        int at = Steps.IndexOf(target);

        if (at < 0)
            return;

        Steps[at] = new LatheStepViewModel(step);
        Rebuild();
    }

    /// <summary>Takes every step out — the sequence is empty again.</summary>
    public void Clear()
    {
        if (Steps.Count == 0)
            return;

        Steps.Clear();
        Rebuild();
    }

    /// <summary>
    /// Takes the last step back out, which is what "지워" said to the console undoes: the list keeps
    /// one name for a step, so the one the operator just heard read back is the one that goes.
    /// </summary>
    /// <returns>The step that was taken out, or <c>null</c> when there was nothing to take out.</returns>
    public LatheStep? RemoveLast()
    {
        if (Steps.Count == 0)
            return null;

        LatheStepViewModel last = Steps[^1];

        Steps.RemoveAt(Steps.Count - 1);
        Rebuild();

        return last.Step;
    }

    /// <summary>Takes one numbered step out — what "2번 지워" names, counted from one.</summary>
    /// <param name="number">The step's number as the list shows it.</param>
    /// <returns>The step that was taken out, or <c>null</c> when there is no step with that number.</returns>
    public LatheStep? Remove(int number)
    {
        LatheStepViewModel? step = Steps.FirstOrDefault(row => row.Number == number);

        if (step is null)
            return null;

        Steps.Remove(step);
        Rebuild();

        return step.Step;
    }

    /// <summary>Takes one step out.</summary>
    [RelayCommand]
    private void RemoveStep(LatheStepViewModel? step)
    {
        if (step is not null && Steps.Remove(step))
            Rebuild();
    }

    /// <summary>Moves a step one place earlier, so it is taken sooner.</summary>
    [RelayCommand]
    private void MoveStepUp(LatheStepViewModel? step) => Move(step, -1);

    /// <summary>Moves a step one place later, so it is taken after the one below it.</summary>
    [RelayCommand]
    private void MoveStepDown(LatheStepViewModel? step) => Move(step, +1);

    /// <summary>Takes every step out; the button only lights up while there is something to clear.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private void ClearSteps() => Clear();

    /// <summary>Moves a step by <paramref name="by"/> places, keeping it on the list.</summary>
    private void Move(LatheStepViewModel? step, int by)
    {
        if (step is null)
            return;

        int from = Steps.IndexOf(step);
        int to = from + by;

        if (from < 0 || to < 0 || to >= Steps.Count)
            return;

        Steps.Move(from, to);
        Rebuild();
    }

    // ── What the list adds up to ────────────────────────

    /// <summary>
    /// Rebuilds the program and the wording from the current steps, and tells whoever is listening.
    /// </summary>
    private void Rebuild()
    {
        var sequence = new LatheSequence
        {
            Settings = _settings,
            Steps = Steps.Select(line => line.Step).ToList(),
        };

        _program = _transpiler.Transpile(sequence);

        for (int index = 0; index < Steps.Count; index++)
        {
            Steps[index].Number = index + 1;
            Steps[index].Caption = Caption(Steps[index].Step);
        }

        OnPropertyChanged(nameof(Count));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Program));
        OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(Error));
        OnPropertyChanged(nameof(CanRun));
        ClearStepsCommand.NotifyCanExecuteChanged();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A step said in the operator's own language: what it does, and the numbers it does it with.</summary>
    private string Caption(LatheStep step) => step.Type switch
    {
        LatheStepType.Rapid => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepRapid", "Rapid {0}"), Axes(step)),
        LatheStepType.Feed => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepFeed", "Feed {0} F{1}"), Axes(step), N(_settings.FeedRate)),
        LatheStepType.Facing => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepFaceShort", "Face {0} deep"), N(step.Depth)),
        LatheStepType.Turning => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepTurnShort", "Turn Ø{0}→Ø{1} over {2}"),
            N(step.StartDiameter), N(step.EndDiameter), N(step.Length)),
        LatheStepType.Profiling => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepProfileShort", "Shoulder Ø{0} over {1}"), N(step.TargetDiameter), N(step.Length)),
        LatheStepType.Grooving => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepGrooveShort", "Groove Ø{0} wide {1} at {2}"),
            N(step.TargetDiameter), N(step.GrooveWidth), N(step.Length)),
        LatheStepType.Boring => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepBoreShort", "Bore Ø{0}→Ø{1} deep {2}"),
            N(step.StartDiameter), N(step.TargetDiameter), N(step.Length)),
        LatheStepType.Threading => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepThreadShort", "Thread M{0}×{1} over {2}"),
            N(step.TargetDiameter), N(step.Pitch), N(step.Length)),
        LatheStepType.SpindleOn => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepSpindleOn", "Spindle {0} {1}"), step.Clockwise ? "M3" : "M4",
            N(step.SpindleRpm > 0 ? step.SpindleRpm : _settings.SpindleRpm)),
        LatheStepType.SpindleOff => Text("Lathe_StepSpindleOff", "Spindle stop"),
        LatheStepType.Dwell => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepDwell", "Dwell {0}s"), N(step.DwellSeconds)),
        _ => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_StepComment", "Note: {0}"), step.Text ?? string.Empty),
    };

    /// <summary>The axis words a move names, so its caption reads like the move it makes.</summary>
    private static string Axes(LatheStep step)
    {
        var words = new List<string>(2);

        if (step.X is double x)
            words.Add($"X{N(x)}");

        if (step.Z is double z)
            words.Add($"Z{N(z)}");

        return words.Count == 0 ? string.Empty : string.Join(' ', words);
    }

    /// <summary>A value as the list shows it.</summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>
    /// A UI string in the operator's language. The list's own wording is built in code (it carries
    /// numbers), so it is resolved through the same dictionaries the views use — falling back to
    /// English where no UI framework registered a service.
    /// </summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
