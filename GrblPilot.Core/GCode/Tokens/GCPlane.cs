/*
 * GCPlane.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G17/G18/G19 working-plane selection.
/// </summary>
public class GCPlane : GCodeToken
{
    public GCPlane()
    { }

    public GCPlane(Commands cmd, uint lnr, bool blockDelete)
        : base(cmd, lnr, blockDelete)
    { }

    public Plane Plane => Command == Commands.G17 ? Plane.XY
                        : (Command == Commands.G18 ? Plane.XZ : Plane.YZ);

    public int Axis0 => Plane == Plane.XY ? 0 : (Plane == Plane.XZ ? 2 : 1);
    public int Axis1 => Plane == Plane.XY ? 1 : (Plane == Plane.XZ ? 0 : 2);
    public int AxisLinear => Plane == Plane.XY ? 2 : (Plane == Plane.XZ ? 1 : 0);
}
