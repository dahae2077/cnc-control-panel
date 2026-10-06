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
/// <para>
/// The set is the handful a small mill is actually driven with by hand: smoothing a face, clearing a
/// rectangular pocket, boring a round pocket (a hole), cutting a straight slot, profiling a part out of
/// the stock, and peck drilling a hole. Each one is a self-contained pattern an operator could follow
/// with the handwheels; anything that needs a real CAM — a contoured profile with lead-in and lead-out,
/// rest machining, 3D surfacing, thread milling — is deliberately not here.
/// </para>
/// <para>
/// X0 Y0 is the operator's own zero, and where that zero sits is the operation's business: the face and
/// the rectangular pocket start at the corner of the area, a round pocket and a drilling at the hole's
/// centre, a slot at its near end, and a contour around the outside of the part. Z0 is the top of the
/// stock, so every cutting move is at a negative Z.
/// </para>
/// </remarks>
public enum MillingOperation
{
    /// <summary>Face a rectangular area flat: sweep along X, step over in Y, once per depth level.</summary>
    Face,

    /// <summary>Clear a rectangular pocket to depth, keeping the tool inside the walls.</summary>
    RectangularPocket,

    /// <summary>Bore a round pocket (a hole) with an end mill: a helical entry, then widening circles.</summary>
    CircularPocket,

    /// <summary>Cut a straight slot one tool width wide, from the zero along X.</summary>
    Slot,

    /// <summary>Profile a rectangular part out of the stock, the tool running round its outside.</summary>
    Contour,

    /// <summary>Peck drill a hole the size of the tool at the zero, clearing the chips between pecks.</summary>
    Drill,
}
