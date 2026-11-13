/*
 * LatheChatIntent.cs - part of ioSender UI library
 *
 * What a line asked the console to do to the sequence, apart from adding to it.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// What the operator said about the steps already stacked, rather than about a cut.
/// </summary>
/// <remarks>
/// A line that is misread has to be undoable in the same words it was said in: a turner who hears
/// "테이퍼를 냅니다" for a bar they meant to take a face off says "지워", not "click the delete row".
/// The conversation reads that as an intent and the console applies it, because the console is what
/// owns the list.
/// </remarks>
public enum LatheChatIntent
{
    /// <summary>The line was about a step or a setting, not about the list.</summary>
    None,

    /// <summary>Take the last step back out.</summary>
    Undo,

    /// <summary>Take one numbered step out.</summary>
    Remove,

    /// <summary>Take every step out.</summary>
    Clear,
}
