/*
 * GCCoordinateSystem.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for coordinate-system selection: G54–G59, G59.1–3, G92, G28, G30.
/// </summary>
public class GCCoordinateSystem : GCAxisCommand9
{
    public GCCoordinateSystem()
    { }

    public GCCoordinateSystem(Commands cmd, uint lnr, uint p, double[] values,
                              AxisFlags axisFlags, bool blockDelete)
        : base(cmd, lnr, values, axisFlags, blockDelete)
    {
        L = 0;
        P = p;
        R = double.NaN;
    }

    public GCCoordinateSystem(Commands cmd, uint lnr, uint l, uint p, double[] values,
                              double r, AxisFlags axisFlags, bool blockDelete)
        : base(cmd, lnr, values, axisFlags, blockDelete)
    {
        L = l;
        P = p;
        R = l == 2 ? r : double.NaN;
    }

    public uint L { get; set; }
    public uint P { get; set; }
    public double R { get; set; }

    public string Code => "Current,G54,G55,G56,G57,G58,G59,G59.1,G59.2,G59.3,G92,G28,G30"
        .Split(',').ToArray()[P];

    public new string ToString()
    {
        return base.ToString() + (L > 0 ? "L" + L : "") + "P" + P
             + (double.IsNaN(R) ? "" : "R" + R.ToInvariantString());
    }
}
