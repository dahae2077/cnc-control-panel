/*
 * GCQuadraticSpline.cs - part of ioSender Core library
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
/// Token for G5.1 quadratic (Bezier) spline with I, J control-point offsets.
/// </summary>
public class GCQuadraticSpline : GCAxisCommand3
{
    public GCQuadraticSpline()
    { }

    public GCQuadraticSpline(Commands cmd, uint lnr, double[] xyz_values, AxisFlags axisFlags,
                             double[] ij_values, bool blockDelete)
        : base(cmd, lnr, xyz_values, axisFlags, blockDelete)
    {
        Array.Copy(ij_values, IJvalues, 2);
    }

    [XmlIgnore]
    private double[] IJvalues { get; set; } = new double[2];
    public double I { get { return IJvalues[0]; } set { IJvalues[0] = value; } }
    public double J { get { return IJvalues[1]; } set { IJvalues[1] = value; } }

    public new string ToString()
    {
        string s = base.ToString();
        s += "I" + I.ToInvariantString() + "J" + J.ToInvariantString();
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
        Point2D first = new Point2D(start[0] + (I * 2d) / 3d, start[1] + (J * 2d) / 3d);
        Point2D second = new Point2D(X + ((start[0] + I - X) * 2d / 3d),
                                     Y + ((start[1] + J - Y) * 2d / 3d));

        return GCSpline.GeneratePoints(start, first, second, Values, arcResolution);
    }
}
