/*
 * IMillingNarrator.cs - part of ioSender Core library
 *
 * The console's sentences: what the cut will do, what the job is made of, and why a move was refused.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// Says a milling job back to the operator in the words a job shop uses.
/// </summary>
/// <remarks>
/// The narrator owns the wording, not the decision: <see cref="MillingAdvisor"/> and
/// <see cref="MillingSafety"/> decide, and this turns their numbers into the sentence the console shows.
/// Keeping the sentences in Core lets a unit test read exactly what the operator will see, without a UI.
/// </remarks>
public interface IMillingNarrator
{
    /// <summary>The read-back before a cut: tool, material, depth, passes, feed, spindle and time.</summary>
    /// <param name="operation">The operation the advice is for.</param>
    /// <param name="material">The material the operator named.</param>
    /// <param name="advice">The recommended numbers.</param>
    /// <param name="program">The program those numbers generate.</param>
    /// <param name="spindle">Whether the program may start the spindle.</param>
    string ReadBack(MillingOperationSpec operation, MillingMaterial material, MillingAdvice advice,
                    MillingProgram program, MillingSpindleControl spindle = MillingSpindleControl.Manual);

    /// <summary>The whole job in one line: stock, operations in cutting order, spindle policy.</summary>
    /// <param name="job">The job to describe.</param>
    string Plan(MillingJob job);

    /// <summary>A program's size in one line: operations, levels, tools and estimated time.</summary>
    /// <param name="program">The program to describe.</param>
    string Summary(MillingProgram program);

    /// <summary>The sentence for a safety finding — what is wrong and what to do about it.</summary>
    /// <param name="issue">The finding to explain.</param>
    string Explain(MillingSafetyIssue issue);
}
