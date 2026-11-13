/*
 * MillingConsoleState.cs - part of ioSender UI library
 *
 * What the machine is doing, as the console's own band says it.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The console's state band: waiting, tracing, cutting, held, or stopped by something.
/// </summary>
/// <remarks>
/// Kept out of the conversation on purpose — the prompt says what is being asked, this says what the
/// machine is doing — and shown as colour, word and icon together, because a touch panel is read from
/// across the shop.
/// </remarks>
public enum MillingConsoleState
{
    /// <summary>Nothing is moving; the console is waiting on the operator.</summary>
    Waiting,

    /// <summary>The air run is in flight, above the stock.</summary>
    AirRun,

    /// <summary>The cut is in flight.</summary>
    Cutting,

    /// <summary>The operator held the feed; the program is waiting for "계속".</summary>
    Paused,

    /// <summary>The run ended badly, or a gate refused it.</summary>
    Error,
}
