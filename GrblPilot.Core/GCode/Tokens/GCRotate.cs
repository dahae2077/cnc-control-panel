/*
 * GCRotate.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G68/G69 coordinate system rotation.
/// </summary>
public class GCRotate : GCAxisCommand3
{
    public GCRotate()
    { }

    public GCRotate(Commands command, uint lnr, double[] values, AxisFlags axisFlags,
                    double r, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    {
        R = r;
    }

    public double R { get; set; }

    public new string ToString()
    {
        return base.ToString() + "R" + R.ToInvariantString();
    }
}
