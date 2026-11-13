/*
 * MillingSpindleControl.cs - part of ioSender Core library
 *
 * Whether the program turns the spindle on, or the operator does.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// Who starts and stops the spindle.
/// </summary>
/// <remarks>
/// The default is <see cref="Manual"/>: the operator stands at the machine, starts the spindle and tells
/// the console it is running. A program that turns a router spindle on and off by itself is a convenience
/// only when the controller is wired for it, so <see cref="Program"/> is an explicit setting — and the
/// console still asks before the first cut.
/// </remarks>
public enum MillingSpindleControl
{
    /// <summary>The operator starts and stops the spindle; the program carries no M3/M5.</summary>
    Manual,

    /// <summary>The program starts the spindle with M3 and stops it with M5.</summary>
    Program,
}
