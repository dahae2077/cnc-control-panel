/*
 * ILatheNarrator.cs - part of ioSender Core library
 *
 * Puts a step into the words the operator reads: the console says what it is about to do before it
 * does it.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Turns a step, a sequence and the settings they share into Korean sentences a turner reads.
/// </summary>
/// <remarks>
/// <para>
/// The console is meant to be worked by talking, not by reading GCode: the operator says what to cut,
/// the console says back what it understood, and the press that follows is a confirmation rather than
/// a leap of faith. This is the "says back" half — the other half is <see cref="ILatheCommandParser"/>,
/// which reads the operator's own sentence into a step.
/// </para>
/// <para>
/// Pure and culture-independent: numbers are written invariantly, so a Korean console and an English
/// one describe the same cut. The script's own words (<see cref="LatheScript"/>) are the machine's
/// spelling of a step; these are the operator's.
/// </para>
/// </remarks>
public interface ILatheNarrator
{
    /// <summary>
    /// One step as a sentence the console says before taking it.
    /// </summary>
    /// <param name="step">The step about to be taken.</param>
    /// <param name="settings">The sizes, feeds and spindle every step shares.</param>
    string Step(LatheStep step, LatheParameters settings);

    /// <summary>
    /// One step as a short label — what a sequence row, a drawing or a status line can hold.
    /// </summary>
    /// <param name="step">The step to name.</param>
    /// <param name="settings">The sizes, feeds and spindle every step shares.</param>
    string Summary(LatheStep step, LatheParameters settings);

    /// <summary>The whole sequence in one line: how many steps, and what they do.</summary>
    string Sequence(LatheSequence sequence);

    /// <summary>The settings every step shares, in one line — what the job is set up with.</summary>
    string Settings(LatheParameters settings);
}
