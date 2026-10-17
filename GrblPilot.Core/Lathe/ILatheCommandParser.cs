/*
 * ILatheCommandParser.cs - part of ioSender Core library
 *
 * Reads the operator's own Korean line into one step.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Reads one Korean line — "외경 20에서 16까지 30", "나사 M16x1.5 길이 15" — into the step it asks for.
/// </summary>
/// <remarks>
/// <para>
/// The console is worked by talking: the operator says what to cut, the console says back what it
/// understood (<see cref="ILatheNarrator"/>) and adds the step. This is the "understands" half.
/// </para>
/// <para>
/// It is a small, fixed grammar rather than a language model: the words are the ones the console
/// itself uses (단면 · 외경 · 단차 · 홈 · 내경 · 나사 …), sizes are millimetres, and a word it does not
/// know is reported rather than guessed at. That is what makes the answer the same every time and
/// testable without a network.
/// </para>
/// <para>
/// What a line leaves out falls back to the sequence's own settings — a bare "단면" faces by the
/// setting's depth, "외경 16" brings the bar down to Ø16 over the setting's length — so a short
/// sentence is a complete instruction. What cannot be defaulted (a bore's finished size, a move with
/// no axis) is reported, and the console asks again.
/// </para>
/// </remarks>
public interface ILatheCommandParser
{
    /// <summary>The words the console understands, in the order it lists them to an operator.</summary>
    IReadOnlyList<string> Keywords { get; }

    /// <summary>
    /// Reads one line into the step it asks for, or reports what it was missing.
    /// </summary>
    /// <param name="line">The operator's line, with or without units and particles.</param>
    /// <param name="settings">The settings a line that names nothing of its own falls back on.</param>
    LatheCommandResult Parse(string line, LatheParameters settings);
}
