/*
 * LatheWarning.cs - part of ioSender Core library
 *
 * One thing the console says about a sequence before it runs.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// One warning about a sequence, with the numbers that made it — so the console can say which step,
/// which axis and by how much.
/// </summary>
public sealed record LatheWarning
{
    /// <summary>What is wrong.</summary>
    public required LatheWarningKind Kind { get; init; }

    /// <summary>The step it is about, or -1 when it is about the settings every step shares.</summary>
    public int StepIndex { get; init; } = -1;

    /// <summary>The axis it is about — <c>X</c> or <c>Z</c> — or <c>' '</c> when no axis is involved.</summary>
    public char Axis { get; init; } = ' ';

    /// <summary>The number the step asks for, in the program's own frame (mm, X as a diameter).</summary>
    public double Value { get; init; }

    /// <summary>The number it would have to stay inside.</summary>
    public double Limit { get; init; }
}
