/*
 * GCCannedCycle.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for canned drilling cycles: G73, G81–G89.
/// </summary>
public class GCCannedDrill : GCAxisCommand3
{
    public GCCannedDrill()
    { }

    // G81, G85
    public GCCannedDrill(Commands command, uint lnr, double[] values, AxisFlags axisFlags,
                         double r, uint l, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    {
        R = r;
        L = l == 0 ? 1 : l;
        P = Q = 0d;
    }

    // G82, G86, G89
    public GCCannedDrill(Commands command, uint lnr, double[] values, AxisFlags axisFlags,
                         double r, uint l, double p, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    {
        R = r;
        L = l == 0 ? 1 : l;
        P = p;
        Q = 0d;
    }

    // G73, G83 (P always 0 for these)
    public GCCannedDrill(Commands command, uint lnr, double[] values, AxisFlags axisFlags,
                         double r, uint l, double p, double q, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    {
        R = r;
        L = l == 0 ? 1 : l;
        P = p;
        Q = q;
    }

    public uint L { get; set; }
    public double P { get; set; }
    public double Q { get; set; }
    public double R { get; set; }

    public new string ToString()
    {
        return base.ToString()
             + (double.IsNaN(R) ? "" : "R" + R.ToInvariantString())
             + (L <= 1 ? "" : "L" + L.ToString())
             + (P == 0d ? "" : "P" + P.ToInvariantString())
             + (Q == 0d ? "" : "Q" + Q.ToInvariantString());
    }
}
