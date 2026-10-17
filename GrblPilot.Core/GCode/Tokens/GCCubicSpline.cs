/*
 * GCCubicSpline.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;
using System.Xml.Serialization;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G5 cubic (Bezier) spline with I, J, P, Q control-point offsets.
/// </summary>
public class GCCubicSpline : GCAxisCommand3
{
    public GCCubicSpline()
    { }

    public GCCubicSpline(Commands cmd, uint lnr, double[] xyz_values, AxisFlags axisFlags,
                         double[] ijpq_values, bool blockDelete)
        : base(cmd, lnr, xyz_values, axisFlags, blockDelete)
    {
        Array.Copy(ijpq_values, IJPQKvalues, 4);
    }

    [XmlIgnore]
    private double[] IJPQKvalues { get; set; } = new double[4];
    public double I { get { return IJPQKvalues[0]; } set { IJPQKvalues[0] = value; } }
    public double J { get { return IJPQKvalues[1]; } set { IJPQKvalues[1] = value; } }
    public double P { get { return IJPQKvalues[2]; } set { IJPQKvalues[2] = value; } }
    public double Q { get { return IJPQKvalues[3]; } set { IJPQKvalues[3] = value; } }

    public new string ToString()
    {
        string s = base.ToString();
        s += "I" + I.ToInvariantString() + "J" + J.ToInvariantString()
           + "P" + P.ToInvariantString() + "Q" + Q.ToInvariantString();
        return s;
    }

    public GcodeBoundingBox GetBoundingBox(Plane plane, double[] start, bool isRelative = false)
    {
        GcodeBoundingBox bbox = new GcodeBoundingBox();
        List<Point3D> points = GeneratePoints(start, 0.01d, isRelative);

        bbox.AddPoint(plane, start[0], start[1], Z);
        foreach (Point3D p in points)
            bbox.AddPoint(plane, p.X, p.Y, Z);

        bbox.Conclude();
        return bbox;
    }

    public List<Point3D> GeneratePoints(double[] start, double arcResolution, bool isRelative = false)
    {
        return GCSpline.GeneratePoints(start,
            new Point2D(start[0] + I, start[1] + J),
            new Point2D(X + P, Y + Q),
            Values, arcResolution);
    }
}
