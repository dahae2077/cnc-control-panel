/*
 * MillingBandStep.cs - part of ioSender UI library
 *
 * One of the eight names in the console's step band: the number, the word, and whether it is behind
 * the operator, on screen, or still ahead.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// One step of the band above the talk.
/// </summary>
/// <remarks>
/// The band says where the conversation is and nothing else — the question under the talk says what
/// is being asked. That is why a step is a number, a name and three flags: the view colours it, and
/// no sentence is needed.
/// </remarks>
/// <param name="Number">The step's sign: ① through ⑧.</param>
/// <param name="Name">The step's word, as the conversation names it.</param>
/// <param name="IsDone">Whether the operator has already answered this step.</param>
/// <param name="IsNow">Whether this is the step being asked now.</param>
/// <param name="AutomationId">The id the band's chip carries.</param>
public sealed record MillingBandStep(string Number, string Name, bool IsDone, bool IsNow, string AutomationId);
