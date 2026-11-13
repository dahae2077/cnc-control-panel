/*
 * MillingChoice.cs - part of ioSender UI library
 *
 * One of the big words the operator presses: what it says, and the key the console reads.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// An answer button: the words on it, and the console key it sends.
/// </summary>
/// <remarks>
/// The key is what <see cref="MillingConsoleViewModel.AnswerAsync"/> reads, so a scenario can press an
/// answer without a button being in the way, and the view never has to know what an answer means. Keys
/// are stable ("shape:Face", "cut:start") while the label is the operator's own language.
/// </remarks>
/// <param name="Key">The console key this button sends.</param>
/// <param name="Label">What the operator reads on the button.</param>
public sealed record MillingChoice(string Key, string Label)
{
    /// <summary>The id the button carries, so a scenario presses it the way the operator does.</summary>
    public string AutomationId => $"milling.choice.{Key}";
}
