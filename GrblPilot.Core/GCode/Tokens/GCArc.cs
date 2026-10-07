/*
 * GCArc.cs - part of ioSender Core library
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
/// Token for G2/G3 arc commands with IJK or radius center specification.
/// </summary>
public class GCArc : GCAxisCommand3
{
    private bool center_ok = false;
    private double[]? center;
    private double[] end = new double[3];
    private double r = 0d;

    public GCArc()
    { }

    public GCArc(Commands cmd, uint lnr, double[] xyz_values, AxisFlags axisFlags,
                 double[] ijk_values, IJKFlags ijkFlags, double r, int p,
                 IJKMode ijkMode, bool blockDelete)
        : base(cmd, lnr, xyz_values, axisFlags, blockDelete)
    {
        Array.Copy(ijk_values, IJKvalues, 3);
        Array.Copy(Values, end, 3);
        P = p;
        IJKMode = ijkMode;
        IsClocwise = cmd == Commands.G2;
        if ((IjkFlags = ijkFlags) == IJKFlags.None)
            R = this.r = r;
    }

    public GCArc(Commands cmd, uint lnr, double[] xyz_values, AxisFlags axisFlags,
                 double[] ijk_values, IJKFlags ijkFlags, double r, int p,
                 IJKMode ijkMode, bool isClocwise, bool blockDelete)
        : base(cmd, lnr, xyz_values, axisFlags, blockDelete)
    {
        Array.Copy(ijk_values, IJKvalues, 3);
        Array.Copy(Values, end, 3);
        P = p;
        IJKMode = ijkMode;
        IsClocwise = isClocwise;
        if ((IjkFlags = ijkFlags) == IJKFlags.None)
            R = this.r = r;
    }

    public IJKFlags IjkFlags { get; set; }

    [XmlIgnore]
    public double[] IJKvalues { get; set; } = new double[3];
    public double I { get { return IJKvalues[0]; } set { IJKvalues[0] = value; } }
    public double J { get { return IJKvalues[1]; } set { IJKvalues[1] = value; } }
    public double K { get { return IJKvalues[2]; } set { IJKvalues[2] = value; } }
    public double R { get; set; }
    public int P { get; set; }
    public IJKMode IJKMode { get; set; }
    /// <summary>True when the block gave a radius (R) instead of a centre (I/J/K).</summary>
    /// <remarks>
    /// This asks which words the block carried, not whether the I/J/K values are NaN: the
    /// tokenizer clears them to zero for a block that has none, so the NaN test was never true
    /// and every R-form arc resolved as if the block had named the centre (0, 0) — the arc of an
    /// I/J/K block whose offsets are all zero.
    /// </remarks>
    public bool IsRadiusMode => IjkFlags == IJKFlags.None;
    public bool IsClocwise { get; private set; }

    public new string ToString()
    {
        string s = base.ToString();

        if (IsRadiusMode)
            s += "R" + R.ToInvariantString();
        else
            foreach (int i in IjkFlags.ToIndices())
                s += GCodeTokenHelper.IjkFlag[i].ToString() + IJKvalues[i].ToInvariantString();

        if (P > 0)
            s += 'P' + P.ToString();

        return s;
    }

    public double[] GetCenter(Plane plane, double[] start, bool isRelative = false)
    {
        if (!center_ok)
        {
            if (isRelative)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (i != plane.AxisLinear())
                        end[i] = AxisFlags.HasFlag(GCodeTokenHelper.AxisFlag[i])
                            ? end[i] + start[i] : start[i];
                }
            }

            if (IsRadiusMode)
                center = ConvertRToCenter(plane, start);
            else
                center = UpdateCenterWithCommand(plane, start);

            center_ok = true;
        }

        return center!;
    }

    public GcodeBoundingBox GetBoundingBox(Plane plane, double[] start, bool isRelative = false)
    {
        GcodeBoundingBox bbox = new GcodeBoundingBox();

        if (!center_ok)
            GetCenter(plane, start, isRelative);

        double startAngle = GetStartAngle(plane, start, isRelative);
        double endAngle = GetEndAngle(plane, start, isRelative);

        double z1 = Math.Min(start[plane.AxisLinear()], end[plane.AxisLinear()]);
        double z2 = Math.Max(start[plane.AxisLinear()], end[plane.AxisLinear()]);

        if (startAngle == endAngle || P > 1)
        {
            bbox.AddPoint(plane, center![0] - r, center[1] - r, z1);
            bbox.AddPoint(plane, center[0] + r, center[1] + r, z2);
        }
        else
        {
            double sweep;
            double x1 = Math.Min(start[plane.Axis0()], end[plane.Axis0()]);
            double y1 = Math.Min(start[plane.Axis1()], end[plane.Axis1()]);
            double x2 = Math.Max(start[plane.Axis0()], end[plane.Axis0()]);
            double y2 = Math.Max(start[plane.Axis1()], end[plane.Axis1()]);

            if (!IsClocwise && endAngle < startAngle)
                sweep = ((Math.PI * 2d - startAngle) + endAngle);
            else if (IsClocwise && endAngle > startAngle)
                sweep = ((Math.PI * 2d - endAngle) + startAngle);
            else
                sweep = Math.Abs(endAngle - startAngle);

            bbox.AddPoint(plane, x1, y1, z1);
            bbox.AddPoint(plane, x2, y2, z2);

            int q = GetQuadrant(startAngle);

            if (q != GetQuadrant(endAngle))
            {
                while (sweep > 0d)
                {
                    switch (q)
                    {
                        case 1:
                            if (IsClocwise)
                                bbox.AddPoint(plane, center![0] + r, center[1], z1);
                            else
                                bbox.AddPoint(plane, center![0], center[1] + r, z1);
                            q = IsClocwise ? 4 : 2;
                            break;
                        case 2:
                            if (IsClocwise)
                                bbox.AddPoint(plane, center![0], center[1] + r, z1);
                            else
                                bbox.AddPoint(plane, center![0] - r, center[1], z1);
                            q = IsClocwise ? 1 : 3;
                            break;
                        case 3:
                            if (IsClocwise)
                                bbox.AddPoint(plane, center![0] - r, center[1], z1);
                            else
                                bbox.AddPoint(plane, center![0], center[1] - r, z1);
                            q = IsClocwise ? 2 : 4;
                            break;
                        case 4:
                            if (IsClocwise)
                                bbox.AddPoint(plane, center![0], center[1] - r, z1);
                            else
                                bbox.AddPoint(plane, center![0] + r, center[1], z1);
                            q = IsClocwise ? 3 : 1;
                            break;
                    }
                    sweep -= Math.PI / 2d;
                }
            }
        }

        bbox.Conclude();
        return bbox;
    }

    public double GetStartAngle(Plane plane, double[] start, bool isRelative = false)
    {
        if (!center_ok)
            GetCenter(plane, start, isRelative);

        return GetAngle(center!, start[plane.Axis0()], start[plane.Axis1()]);
    }

    public double GetEndAngle(Plane plane, double[] start, bool isRelative = false)
    {
        if (!center_ok)
            GetCenter(plane, start, isRelative);

        return GetAngle(center!, end[plane.Axis0()], end[plane.Axis1()]);
    }

    public List<Point3D> GeneratePoints(Plane plane, double[] start, double arcResolution, bool isRelative = false)
    {
        double sweep;
        int numPoints;
        List<Point3D> pts = new List<Point3D>();

        double startAngle = GetStartAngle(plane, start, isRelative);
        double endAngle = GetEndAngle(plane, start, isRelative);
        double[] endPt = new double[3];
        Array.Copy(this.end, endPt, 3);

        if (!AxisFlags.HasFlag(GCodeTokenHelper.AxisFlag[plane.AxisLinear()]))
            endPt[plane.AxisLinear()] = start[plane.AxisLinear()];
        else if (isRelative)
            endPt[plane.AxisLinear()] = start[plane.AxisLinear()] + endPt[plane.AxisLinear()];

        double delta_linear = endPt[plane.AxisLinear()] - start[plane.AxisLinear()];

        if (startAngle == endAngle)
            sweep = Math.PI * 2d;
        else
        {
            if (endAngle == 0d)
                endAngle = Math.PI * 2d;

            if (!IsClocwise && endAngle < startAngle)
                sweep = ((Math.PI * 2d - startAngle) + endAngle);
            else if (IsClocwise && endAngle > startAngle)
                sweep = ((Math.PI * 2d - endAngle) + startAngle);
            else
                sweep = Math.Abs(endAngle - startAngle);
        }

        if (P > 1)
        {
            int passes = P - 1;
            double arc_travel = Math.PI * 2d * passes + sweep;

            if (arcResolution > 1d)
                numPoints = (int)arcResolution;
            else
                numPoints = Math.Max(1, (int)Math.Floor(Math.Abs(0.5d * Math.PI * 2d * r) /
                    Math.Sqrt(arcResolution * (2.0f * r - arcResolution))));

            while (passes-- > 0)
                pts.AddRange(GeneratePointsAlongArcBDring(plane, start, start, startAngle,
                    Math.PI * 2d, numPoints, delta_linear / arc_travel * 2d * Math.PI / numPoints, false));

            delta_linear = endPt[plane.AxisLinear()] - start[plane.AxisLinear()];
        }

        if (arcResolution > 1d)
            numPoints = (int)Math.Max(8d, sweep * arcResolution / (Math.PI * 2d));
        else
            numPoints = Math.Max(1, (int)Math.Floor(Math.Abs(0.5d * sweep * r) /
                Math.Sqrt(arcResolution * (2.0f * r - arcResolution))));

        pts.AddRange(GeneratePointsAlongArcBDring(plane, start, endPt, startAngle,
            sweep, numPoints, delta_linear / numPoints, true));

        return pts;
    }

    // ---- private helpers ----

    private static int GetQuadrant(double angle)
    {
        int q = 4;
        double da = Math.PI * 2d;
        while ((da - Math.PI / 2d) > angle)
        {
            q--;
            da -= Math.PI / 2d;
        }
        return q;
    }

    private static double GetAngle(double[] start, double endX, double endY)
    {
        double deltaX = endX - start[0];
        double deltaY = endY - start[1];
        double angle;

        if (deltaX != 0d)
        {
            if (deltaY >= 0d)
            {
                if (deltaX > 0d)
                    angle = Math.Atan(deltaY / deltaX);
                else
                    angle = Math.PI - Math.Abs(Math.Atan(deltaY / deltaX));
            }
            else if (deltaX < 0d)
                angle = Math.PI + Math.Abs(Math.Atan(deltaY / deltaX));
            else
                angle = Math.PI * 2d - Math.Abs(Math.Atan(deltaY / deltaX));
        }
        else
        {
            angle = deltaY > 0d ? Math.PI / 2d : Math.PI * 3d / 2d;
        }

        return angle;
    }

    private double[] UpdateCenterWithCommand(Plane plane, double[] initial)
    {
        double[] newPoint = new double[2];

        if (IJKMode == IJKMode.Incremental)
        {
            newPoint[0] = initial[plane.Axis0()] + IJKvalues[plane.Axis0()];
            newPoint[1] = initial[plane.Axis1()] + IJKvalues[plane.Axis1()];
        }
        else
        {
            newPoint[0] = IJKvalues[plane.Axis0()];
            newPoint[1] = IJKvalues[plane.Axis1()];
        }

        if (r == 0d)
            r = Math.Sqrt(IJKvalues[plane.Axis0()] * IJKvalues[plane.Axis0()] +
                          IJKvalues[plane.Axis1()] * IJKvalues[plane.Axis1()]);

        return newPoint;
    }

    private double[] ConvertRToCenter(Plane plane, double[] start)
    {
        center = new double[2];

        double x = end[plane.Axis0()] - start[plane.Axis0()];
        double y = end[plane.Axis1()] - start[plane.Axis1()];

        double chordSquared = x * x + y * y;

        // The block describes no arc: it carries no radius, or the ends are further apart than
        // the diameter the radius allows (a control rejects such a block). A radius of zero
        // around the start point is the one answer that cannot poison the geometry with NaN:
        // the arc degenerates to the straight line between the two ends.
        if (chordSquared <= 0d || 4d * R * R <= chordSquared)
        {
            center[0] = start[plane.Axis0()];
            center[1] = start[plane.Axis1()];
            r = 0d;

            return center;
        }

        double h_x2_div_d = (-Math.Sqrt(4d * R * R - chordSquared)) / Math.Sqrt(chordSquared);

        if (!IsClocwise)
            h_x2_div_d = -h_x2_div_d;

        if (R < 0d)
        {
            h_x2_div_d = -h_x2_div_d;
            r = -R;
        }

        center[0] = start[plane.Axis0()] + 0.5d * (x - (y * h_x2_div_d));
        center[1] = start[plane.Axis1()] + 0.5d * (y + (x * h_x2_div_d));

        return center;
    }

    private List<Point3D> GeneratePointsAlongArcBDring(Plane plane, double[] start, double[] end,
        double startAngle, double sweep, int numPoints, double zIncrement, bool lastTurn)
    {
        Point3D lineEnd = new Point3D();
        List<Point3D> segments = new List<Point3D>();
        double angle;

        for (int i = 0; i < numPoints; i++)
        {
            if (IsClocwise)
                angle = (startAngle - i * sweep / numPoints);
            else
                angle = (startAngle + i * sweep / numPoints);

            if (angle >= Math.PI * 2d)
                angle -= Math.PI * 2d;

            start[plane.Axis0()] = Math.Cos(angle) * r + center![0];
            start[plane.Axis1()] = Math.Sin(angle) * r + center[1];

            lineEnd.X = start[0];
            lineEnd.Y = start[1];
            lineEnd.Z = start[2];

            start[plane.AxisLinear()] += zIncrement;

            segments.Add(lineEnd);
        }

        if (lastTurn)
        {
            lineEnd.X = end[0];
            lineEnd.Y = end[1];
            lineEnd.Z = end[2];
            segments.Add(lineEnd);
        }

        return segments;
    }
}
