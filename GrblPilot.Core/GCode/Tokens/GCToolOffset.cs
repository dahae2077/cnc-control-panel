/*
 * GCToolOffset.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G43 tool-length offset (H word).
/// </summary>
public class GCToolOffset : GCodeToken
{
    public GCToolOffset()
    { }

    public GCToolOffset(Commands cmd, uint lnr, uint h, bool blockDelete)
        : base(cmd, lnr, blockDelete)
    {
        H = h;
    }

    public uint H { get; set; }

    public new string ToString()
    {
        return base.ToString() + "H" + H.ToString();
    }
}

/// <summary>
/// Token for G43.1 / G43.2 dynamic tool-length offsets with axis values.
/// </summary>
public class GCToolOffsets : GCAxisCommand3
{
    public GCToolOffsets()
    { }

    public GCToolOffsets(Commands cmd, uint lnr, double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(cmd, lnr, values, axisFlags, blockDelete)
    { }

    public new string ToString()
    {
        return base.ToString();
    }
}

/// <summary>
/// Token for G10 tool table writes (L, P, R with axis offsets).
/// </summary>
public class GCToolTable : GCAxisCommand3
{
    public GCToolTable()
    { }

    public GCToolTable(Commands cmd, uint lnr, uint l, uint p, double r,
                       double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(cmd, lnr, values, axisFlags, blockDelete)
    {
        P = p;
        R = r;
        L = l;
    }

    public uint L { get; set; }
    public uint P { get; set; }
    public double R { get; set; }

    public new string ToString()
    {
        return base.ToString() + string.Format("L{0}P{1}", L, P)
             + (double.IsNaN(R) ? "" : "R" + R.ToInvariantString());
    }
}
