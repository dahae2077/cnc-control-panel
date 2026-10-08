/*
 * JogCommand.cs - part of ioSender Core library
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Protocol;

/// <summary>
/// One jog move, in the machine's own terms: an axis, a signed distance in mm (or degrees for a
/// rotary axis) and a feed rate. How a wire carries it (Grbl's <c>$J=</c>, a custom frame, …) is
/// the protocol's business, not the caller's.
/// </summary>
/// <param name="Axis">Axis letter, upper case — <c>X</c>, <c>Y</c>, <c>Z</c>, <c>A</c>, …</param>
/// <param name="Distance">Signed travel in mm. A continuous jog uses a distance longer than any travel.</param>
/// <param name="FeedRate">Feed rate for the move, in mm/min.</param>
public readonly record struct JogCommand(char Axis, double Distance, double FeedRate);
