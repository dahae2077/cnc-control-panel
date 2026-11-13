/*
 * MillingChatLine.cs - part of ioSender UI library
 *
 * One line of the console's talk: what the console said, or what the operator pressed.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// One line in the conversation, oldest first.
/// </summary>
/// <remarks>
/// The console speaks in sentences and the operator answers with buttons, so a line is either the
/// console's or the operator's — the view puts the two on different sides and nothing else is needed.
/// </remarks>
public sealed record MillingChatLine
{
    /// <summary>What was said.</summary>
    public required string Text { get; init; }

    /// <summary>Whether the operator said it rather than the console.</summary>
    public bool IsOperator { get; init; }
}
