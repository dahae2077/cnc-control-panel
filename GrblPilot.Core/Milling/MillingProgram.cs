/*
 * MillingProgram.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// A generated milling program: the GCode lines and the little that is known about the run itself.
/// </summary>
/// <remarks>
/// The line count and the pass count travel with the program because the wizard shows them before the
/// operator commits to it, and counting them again from the text would mean parsing it back. An
/// invalid result is the same shape with no lines and an <see cref="Error"/>, so a caller never has to
/// deal with a null program.
/// </remarks>
public sealed record MillingProgram
{
    /// <summary>The program, one GCode block per line, ready for the job runner.</summary>
    public required IReadOnlyList<string> Lines { get; init; }

    /// <summary>How many depth levels the program cuts.</summary>
    public int Passes { get; init; }

    /// <summary>How deep it cuts below the stock's top, in millimetres.</summary>
    public double Depth { get; init; }

    /// <summary>How many operations the program runs.</summary>
    public int Operations { get; init; } = 1;

    /// <summary>How many tool-change stops the program carries.</summary>
    public int ToolChanges { get; init; }

    /// <summary>How long the program should take, estimated from its own moves.</summary>
    public TimeSpan EstimatedTime { get; init; }

    /// <summary>Why there is no program, or <see cref="MillingError.None"/> when there is one.</summary>
    public MillingError Error { get; init; }

    /// <summary>Whether the parameters could be turned into a program.</summary>
    public bool IsValid => Error == MillingError.None;

    /// <summary>A program that could not be generated, and why.</summary>
    public static MillingProgram Invalid(MillingError error) => new()
    {
        Lines = [],
        Error = error,
        Operations = 0,
    };

    /// <summary>A generated program.</summary>
    public static MillingProgram Valid(IReadOnlyList<string> lines, int passes, double depth,
                                       int operations = 1, int toolChanges = 0) => new()
    {
        Lines = lines,
        Passes = passes,
        Depth = depth,
        Operations = operations,
        ToolChanges = toolChanges,
        EstimatedTime = MillingTimeEstimator.Estimate(lines),
    };
}
