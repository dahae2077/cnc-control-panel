/*
 * LatheScriptViewModel.cs - part of ioSender UI library
 *
 * The console's two views of one program: the Korean script the operator reads and edits, the GCode it
 * transpiles to, and the map that keeps a pick in one in step with the other.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The sequence as the operator's own Korean text: the editor, the file it is saved to and opened from,
/// and the lines the two panes highlight as the machine runs.
/// </summary>
/// <remarks>
/// <para>
/// The script is the console's own format, so it is editable: the operator reads what the buttons built,
/// fixes a line and applies it — which is what makes the console usable by someone who knows the work
/// but not the G-words. Applying it goes through the same reader a saved file does, so the editor and a
/// file cannot mean different things.
/// </para>
/// <para>
/// A step is one line of the script and a block of lines of the program (a turn is several passes), so
/// the two panes are lined up through <see cref="LatheProgramMap"/>: picking a line in one shows what it
/// stands for in the other, and the line the machine has reached is highlighted in both.
/// </para>
/// <para>
/// Nothing here owns the sequence: reading a script hands its settings and its steps to the console's
/// own (<see cref="LatheParametersViewModel"/>, <see cref="LatheSequenceViewModel"/>), and the text is
/// rebuilt from what the sequence then holds.
/// </para>
/// </remarks>
public partial class LatheScriptViewModel : ObservableObject
{
    private readonly ILatheScript _script;
    private readonly LatheSequenceViewModel _sequence;
    private readonly LatheParametersViewModel _numbers;
    private readonly IFileDialogService? _fileDialogs;
    private readonly ILocalizationService? _localization;

    /// <summary>The script and the program side by side, with the map that ties a line of one to the other.</summary>
    private LatheProgramMap _map = LatheProgramMap.Empty;

    /// <summary>True while the console is the one moving the panes' lines, so the two do not chase each other.</summary>
    private bool _syncingLines;

    /// <summary>Builds the editor on the console's script format, its sequence and its numbers.</summary>
    /// <param name="script">The console's own file format.</param>
    /// <param name="sequence">The list the script mirrors.</param>
    /// <param name="numbers">The boxes a script's settings are written onto.</param>
    /// <param name="fileDialogs">Save and open dialogs, or none when the head has registered no dialogs.</param>
    /// <param name="localization">The operator's language, or none before a view has registered one.</param>
    public LatheScriptViewModel(ILatheScript script, LatheSequenceViewModel sequence,
                                LatheParametersViewModel numbers, IFileDialogService? fileDialogs = null,
                                ILocalizationService? localization = null)
    {
        _script = script ?? throw new ArgumentNullException(nameof(script));
        _sequence = sequence ?? throw new ArgumentNullException(nameof(sequence));
        _numbers = numbers ?? throw new ArgumentNullException(nameof(numbers));
        _fileDialogs = fileDialogs;
        _localization = localization;
    }

    /// <summary>Raised with the line the console should show as what it last did.</summary>
    public event EventHandler<string>? StatusChanged;

    // ── The text ────────────────────────────────────────

    /// <summary>The sequence as the operator's own Korean text — editable, and what is saved to a file.</summary>
    [ObservableProperty]
    private string _text = string.Empty;

    /// <summary>
    /// Read the script back into the console: the settings and the steps both come from the text. A line
    /// that cannot be read is reported by number and the console is left alone.
    /// </summary>
    [RelayCommand]
    private void Apply() => Say(Read());

    /// <summary>Write the sequence to a file, as the operator's Korean text.</summary>
    [RelayCommand]
    private void Save()
    {
        string? path = _fileDialogs?.SaveFile(
            Word("Lathe_ScriptSave", "Save script"),
            Word("Lathe_ScriptFilter", "Lathe script (*.lathe.txt)|*.lathe.txt|All files (*.*)|*.*"),
            LatheNames.Program(_localization, Word("Lathe_Sequence", "Sequence")).Replace('·', '-').Trim()
                + ".lathe.txt");

        if (path is null)
            return;

        try
        {
            File.WriteAllText(path, _script.Write(_sequence.Snapshot));
            Say(string.Format(CultureInfo.CurrentCulture, Word("Lathe_SavedFormat", "Saved to {0}."), path));
        }
        catch (Exception ex)
        {
            Say(ex.Message);
        }
    }

    /// <summary>Open a script file and read it into the sequence through the same path as the editor.</summary>
    [RelayCommand]
    private void Open()
    {
        string? path = _fileDialogs?.OpenFile(
            Word("Lathe_ScriptOpen", "Open script"),
            Word("Lathe_ScriptFilter", "Lathe script (*.lathe.txt)|*.lathe.txt|All files (*.*)|*.*"));

        if (path is null)
            return;

        try
        {
            Text = File.ReadAllText(path);

            // The read's own message (a line number, or the count) is what matters; the file's name is
            // added so the operator knows which one they opened.
            Say(string.Format(CultureInfo.CurrentCulture,
                Word("Lathe_OpenedFormat", "Opened {0}. {1}"), path, Read()));
        }
        catch (Exception ex)
        {
            Say(ex.Message);
        }
    }

    /// <summary>Puts the current sequence back into the editor, replacing whatever was typed.</summary>
    [RelayCommand]
    private void RebuildScript()
    {
        Text = _script.Write(_sequence.Snapshot);
        Say(Word("Lathe_ScriptRefreshed", "The script is rebuilt from the sequence."));
    }

    /// <summary>Reads the text into the console, and gives back the line that says what came of it.</summary>
    private string Read()
    {
        LatheScriptResult result = _script.Read(Text);

        if (!result.Ok)
        {
            LatheScriptIssue issue = result.Issues.Count > 0
                ? result.Issues[0]
                : new LatheScriptIssue(0, LatheScriptError.UnknownStep);

            return string.Format(CultureInfo.CurrentCulture,
                Word("Lathe_ScriptErrorFormat", "Line {0}: {1}"), issue.Line, Reason(issue.Error));
        }

        _numbers.Apply(result.Sequence!.Settings);
        _sequence.Replace(result.Sequence.Steps);

        return string.Format(CultureInfo.CurrentCulture,
            Word("Lathe_ScriptAppliedFormat", "Read {0} steps from the script."), result.Sequence.Steps.Count);
    }

    /// <summary>The reason a script line could not be read, in the operator's own language.</summary>
    private string Reason(LatheScriptError error) => error switch
    {
        LatheScriptError.UnknownStep =>
            Word("Lathe_ScriptUnknownStep", "that is not a step this console knows."),
        LatheScriptError.UnknownSetting =>
            Word("Lathe_ScriptUnknownSetting", "that is not a setting this console knows."),
        LatheScriptError.MissingValue =>
            Word("Lathe_ScriptMissingValue", "a value the step reads is missing."),
        _ => Word("Lathe_ScriptBadNumber", "that is not a number."),
    };

    // ── The two views of the program, and the run ───────

    /// <summary>
    /// The line of the Korean script that is current, counted from one (0 for none): where the machine
    /// has got to, or the line the operator picked.
    /// </summary>
    [ObservableProperty]
    private int _line;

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
    /// Rebuilds the text from the sequence and re-lines the two panes up — what every change to the
    /// sequence does, so the editor mirrors the list the buttons build.
    /// </summary>
    public void Refresh()
    {
        LatheScriptOutline outline = _script.Outline(_sequence.Snapshot);
        LatheProgram program = _sequence.Transpiled;

        // An invalid program has no blocks to tie to, so there is nothing to line up.
        _map = program.IsValid ? LatheProgramMap.Build(outline, program) : LatheProgramMap.Empty;

        Text = outline.Text;
        SyncLines();
    }

    /// <summary>
    /// Shows where the machine has got to, in both views: the program line the controller reports, and
    /// the script line that asked for it. The shell relays the same line the main screen's listing
    /// follows — worked out from the coordinates the controller reports, not from the lines this app
    /// has had acknowledged (those lead the axes by a planner buffer).
    /// </summary>
    /// <param name="line">The program line the machine is on, counted from one.</param>
    /// <returns>The step the machine is under, counted from zero (-1 when no step stands there).</returns>
    /// <remarks>
    /// The two numbers are not the same one: the script carries its settings above the steps, so a
    /// step's line of the script is not its place in the sequence. What the machine view takes cuts off
    /// the bar by is the <b>step</b> — found through the map's own line-to-step table — while the line of
    /// the script is only what the two panes highlight.
    /// </remarks>
    public int ShowMachineLine(int line)
    {
        if (line <= 0)
            return -1;

        int? scriptLine = _map.ScriptLineFor(line - 1);

        _syncingLines = true;

        try
        {
            ProgramLine = line;
            Line = scriptLine is int at ? at + 1 : 0;
            ProgramSpan = scriptLine is int span ? _map.GCodeLinesFor(span)?.Count ?? 1 : 1;
        }
        finally
        {
            _syncingLines = false;
        }

        return scriptLine is int stepLine ? StepAt(stepLine) : -1;
    }

    /// <summary>
    /// The step whose own line of the script this is, counted from zero — or -1 when no step stands on
    /// that line (a setting, the section heading, a blank).
    /// </summary>
    private int StepAt(int scriptLine)
    {
        for (int step = 0; step < _map.Steps; step++)
        {
            if (_map.ScriptStepLines[step] == scriptLine)
                return step;
        }

        return -1;
    }

    /// <summary>The line the operator picked, in either pane, moves the other.</summary>
    partial void OnLineChanged(int value) => SyncLines(fromScript: true);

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
                if (Line > 0 && _map.GCodeLinesFor(Line - 1) is LatheStepSpan span)
                {
                    ProgramLine = span.Start + 1;
                    ProgramSpan = span.Count;
                }
            }
            else if (ProgramLine > 0 && _map.ScriptLineFor(ProgramLine - 1) is int scriptLine)
            {
                Line = scriptLine + 1;
                ProgramSpan = _map.GCodeLinesFor(scriptLine)?.Count ?? 1;
            }
        }
        finally
        {
            _syncingLines = false;
        }
    }

    /// <summary>Says what the console last did, in the one line the operator reads.</summary>
    private void Say(string text) => StatusChanged?.Invoke(this, text);

    /// <summary>
    /// A UI string in the operator's language. The console's own messages are built in code (they carry
    /// numbers), so they are resolved through the same dictionaries the views use — falling back to
    /// English where no UI framework registered a service.
    /// </summary>
    private string Word(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
