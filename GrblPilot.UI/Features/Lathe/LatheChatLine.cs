/*
 * LatheChatLine.cs - part of ioSender UI library
 *
 * One line of the console's conversation: what the operator said, or what the console answered.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// One line of the console's talk — the operator's own sentence, or the console's answer to it.
/// </summary>
/// <remarks>
/// The console is worked by talking: the operator says what to cut, the console says the step back
/// before it is added. Keeping both directions in one list is what makes the screen read as a
/// conversation rather than as a text box with a status line.
/// </remarks>
public sealed record LatheChatLine
{
    /// <summary>What was said.</summary>
    public required string Text { get; init; }

    /// <summary>Whether the operator said it (rather than the console).</summary>
    public bool IsOperator { get; init; }
}
