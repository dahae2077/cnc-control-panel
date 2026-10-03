/*
 * GCSyncMotion.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G33/G33.1 synchronized motion (tapping / rigid tapping).
/// </summary>
public class GCSyncMotion : GCAxisCommand3
{
    public GCSyncMotion()
    { }

    public GCSyncMotion(Commands command, uint lnr, double[] values, AxisFlags axisFlags,
                        double k, int spindle, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    {
        Spindle = spindle;
        K = k;
    }

    public int Spindle { get; set; }
    public double K { get; set; }

    public new string ToString()
    {
        return base.ToString() + "K" + K.ToInvariantString()
             + (Spindle >= 0 ? "$" + Spindle.ToString() : "");
    }
}
