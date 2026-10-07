/*
 * LatheProgramMap.cs - part of ioSender Core library
 *
 * The two views of one lathe program — the operator's script and the GCode — and the map between them.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// A lathe program as its two views at once: the Korean script the operator reads and edits, the GCode
/// that runs, and the map that ties a line in one to the lines in the other.
/// </summary>
/// <remarks>
/// <para>
/// The two are not one line each: a step is a line in the script and a block of lines in the program (a
/// chamfer is several passes, a thread several more). So the map is not a line-for-line table but a
/// <b>span</b> per step — which is what lets a click on a script line select the program lines it
/// stands for, and the machine reaching a program line light up the script line that asked for it.
/// </para>
/// <para>
/// The two prefaces are written line for line (<see cref="LathePreface"/>), so above the first step the
/// two views agree line by line; below it the spans say what belongs to what.
/// </para>
/// </remarks>
public sealed record LatheProgramMap
{
    /// <summary>The script's lines.</summary>
    public required IReadOnlyList<string> Script { get; init; }

    /// <summary>The program's lines.</summary>
    public required IReadOnlyList<string> GCode { get; init; }

    /// <summary>The script line each step stands on, counted from zero, in step order.</summary>
    public required IReadOnlyList<int> ScriptStepLines { get; init; }

    /// <summary>The program lines each step wrote, in the same step order.</summary>
    public required IReadOnlyList<LatheStepSpan> GCodeStepSpans { get; init; }

    /// <summary>How many steps the program was built from.</summary>
    public int Steps => ScriptStepLines.Count;

    /// <summary>The program line the first step writes — the program's own frame is above it.</summary>
    public int GCodeHeader => GCodeStepSpans.Count > 0 ? GCodeStepSpans[0].Start : GCode.Count;

    /// <summary>
    /// The script line the given program line stands for, counted from zero, or <c>null</c> when the
    /// line belongs to the program's own frame (the preface, the units and the park at the end) rather
    /// than to a step.
    /// </summary>
    public int? ScriptLineFor(int gcodeLine)
    {
        for (int step = 0; step < GCodeStepSpans.Count; step++)
        {
            if (GCodeStepSpans[step].Contains(gcodeLine))
                return ScriptStepLines[step];
        }

        return null;
    }

    /// <summary>
    /// The program lines the given script line stands for, or <c>null</c> when it is not one of the
    /// step lines (the preface, the settings, the section heading, a blank).
    /// </summary>
    public LatheStepSpan? GCodeLinesFor(int scriptLine)
    {
        for (int step = 0; step < ScriptStepLines.Count; step++)
        {
            if (ScriptStepLines[step] == scriptLine)
                return GCodeStepSpans[step];
        }

        return null;
    }

    /// <summary>
    /// Ties a script and the program it describes together. The two must come from the same sequence:
    /// a step line with no program lines behind it (or the other way about) is a mistake in the caller,
    /// so the counts are checked rather than silently mismatched.
    /// </summary>
    public static LatheProgramMap Build(LatheScriptOutline script, LatheProgram program)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(program);

        if (script.StepLines.Count != program.StepSpans.Count)
        {
            throw new ArgumentException(
                $"The script has {script.StepLines.Count} step line(s) and the program {program.StepSpans.Count} " +
                "step block(s): they do not describe the same sequence.", nameof(program));
        }

        return new LatheProgramMap
        {
            Script = script.Lines,
            GCode = program.Lines,
            ScriptStepLines = script.StepLines,
            GCodeStepSpans = program.StepSpans,
        };
    }

    /// <summary>An empty map — nothing written yet.</summary>
    public static LatheProgramMap Empty { get; } = new()
    {
        Script = [],
        GCode = [],
        ScriptStepLines = [],
        GCodeStepSpans = [],
    };
}
