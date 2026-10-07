/*
 * LatheProgram.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// A generated lathe program: the GCode lines and the little that is known about the cut itself.
/// </summary>
/// <remarks>
/// The line count and the pass count travel with the program because the wizard shows them before the
/// operator commits to it, and counting them again from the text would mean parsing it back. An
/// invalid result is the same shape with no lines and an <see cref="Error"/>, so a caller never has to
/// deal with a null program.
/// </remarks>
public sealed record LatheProgram
{
    /// <summary>The program, one GCode block per line, ready for the job runner.</summary>
    public required IReadOnlyList<string> Lines { get; init; }

    /// <summary>
    /// How many passes the program takes: depth levels for facing, roughing plus finishing passes for
    /// turning, boring and profiling, plunges for grooving, and thread passes for threading.
    /// </summary>
    public int Passes { get; init; }

    /// <summary>
    /// The diameter the program aims at, in millimetres — the size the operator checks with a caliper
    /// when the cut is done.
    /// </summary>
    public double FinalDiameter { get; init; }

    /// <summary>
    /// For each step of the sequence the program was built from, the lines that step wrote — what ties
    /// the program to the operator's script (<see cref="LatheProgramMap"/>). Empty for a program built
    /// from one operation.
    /// </summary>
    public IReadOnlyList<LatheStepSpan> StepSpans { get; init; } = [];

    /// <summary>Why there is no program, or <see cref="LatheError.None"/> when there is one.</summary>
    public LatheError Error { get; init; }

    /// <summary>Whether the parameters could be turned into a program.</summary>
    public bool IsValid => Error == LatheError.None;

    /// <summary>A program that could not be generated, and why.</summary>
    public static LatheProgram Invalid(LatheError error) => new() { Lines = [], Error = error };

    /// <summary>A generated program.</summary>
    public static LatheProgram Valid(IReadOnlyList<string> lines, int passes, double finalDiameter,
                                     IReadOnlyList<LatheStepSpan>? stepSpans = null) =>
        new()
        {
            Lines = lines,
            Passes = passes,
            FinalDiameter = finalDiameter,
            StepSpans = stepSpans ?? [],
        };
}
