/*
 * MillingOperation.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The operations the milling wizard generates a program for.
/// </summary>
/// <remarks>
/// The set is the handful a small mill is actually driven with by hand: smoothing a face, clearing a
/// rectangular pocket, and boring a round pocket (a hole) with an end mill. Each one is a self-contained
/// pattern that an operator could follow with a hand wheel; anything that needs a real CAM — a profiled
/// contour with lead-in and lead-out, rest machining, 3D surfacing — is deliberately not here.
/// </remarks>
public enum MillingOperation
{
    /// <summary>Face a rectangular area flat: sweep along X, step over in Y, once per depth level.</summary>
    Face,

    /// <summary>Clear a rectangular pocket to depth, keeping the tool inside the walls.</summary>
    RectangularPocket,

    /// <summary>Bore a round pocket (a hole) with an end mill: a helical entry, then widening circles.</summary>
    CircularPocket,
}
