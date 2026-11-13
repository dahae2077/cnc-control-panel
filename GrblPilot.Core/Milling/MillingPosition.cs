/*
 * MillingPosition.cs - part of ioSender Core library
 *
 * A position in three axes, used for the work zero and the tool's current place.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// A three-axis position in millimetres — a work zero in machine coordinates, or the tool in work
/// coordinates.
/// </summary>
/// <remarks>
/// The two are deliberately the same shape: safety maps one to the other by addition, so a check that
/// mixes them up is visible as a wrong number rather than as a wrong type. The preview has its own
/// two-axis <c>MillingPoint</c>; this one is the machine's third axis, not the drawing's.
/// </remarks>
public readonly record struct MillingPosition(double X, double Y, double Z)
{
    /// <summary>The machine's origin, for a zero that has not been set.</summary>
    public static MillingPosition Zero => new(0, 0, 0);
}
