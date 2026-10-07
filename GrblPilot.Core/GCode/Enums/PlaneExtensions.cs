/*
 * PlaneExtensions.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.GCode.Enums;

/// <summary>
/// Extension methods on the Plane enum for axis index resolution.
/// </summary>
public static class PlaneExtensions
{
    public static int Axis0(this Plane plane) => plane == Plane.XY ? 0 : (plane == Plane.XZ ? 2 : 1);
    public static int Axis1(this Plane plane) => plane == Plane.XY ? 1 : (plane == Plane.XZ ? 0 : 2);
    public static int AxisLinear(this Plane plane) => plane == Plane.XY ? 2 : (plane == Plane.XZ ? 1 : 0);
}
