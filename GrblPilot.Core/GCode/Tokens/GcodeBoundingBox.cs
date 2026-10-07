/*
 * GcodeBoundingBox.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Accumulates 9-axis min/max bounds for GCode preview.
/// </summary>
public class GcodeBoundingBox
{
    public double[] Min = new double[9];
    public double[] Max = new double[9];
    public double[] Size = new double[9];

    public GcodeBoundingBox()
    {
        Reset();
    }

    public void Reset()
    {
        for (int i = 0; i < Min.Length; i++)
        {
            Min[i] = double.MaxValue;
            Max[i] = double.MinValue;
        }
    }

    public void Conclude()
    {
        for (int i = 0; i < Min.Length; i++)
        {
            if (Max[i] == double.MinValue)
                Min[i] = Max[i] = 0.0;
            Size[i] = Math.Abs(Max[i] - Min[i]);
        }
    }

    private void AddPoint(double x, double y, double z)
    {
        Min[0] = Math.Min(Min[0], x);
        Max[0] = Math.Max(Max[0], x);
        Min[1] = Math.Min(Min[1], y);
        Max[1] = Math.Max(Max[1], y);
        Min[2] = Math.Min(Min[2], z);
        Max[2] = Math.Max(Max[2], z);
    }

    public void AddPoint(Plane plane, double x, double y, double z)
    {
        Min[plane.Axis0()] = Math.Min(Min[plane.Axis0()], x);
        Max[plane.Axis0()] = Math.Max(Max[plane.Axis0()], x);
        Min[plane.Axis1()] = Math.Min(Min[plane.Axis1()], y);
        Max[plane.Axis1()] = Math.Max(Max[plane.Axis1()], y);
        Min[plane.AxisLinear()] = Math.Min(Min[plane.AxisLinear()], z);
        Max[plane.AxisLinear()] = Math.Max(Max[plane.AxisLinear()], z);
    }

    public void AddPoint(Plane plane, Point3D point)
    {
        Min[plane.Axis0()] = Math.Min(Min[plane.Axis0()], point.X);
        Max[plane.Axis0()] = Math.Max(Max[plane.Axis0()], point.X);
        Min[plane.Axis1()] = Math.Min(Min[plane.Axis1()], point.Y);
        Max[plane.Axis1()] = Math.Max(Max[plane.Axis1()], point.Y);
        Min[plane.AxisLinear()] = Math.Min(Min[plane.AxisLinear()], point.Z);
        Max[plane.AxisLinear()] = Math.Max(Max[plane.AxisLinear()], point.Z);
    }

    public void AddPoint(Point3D point)
    {
        Min[0] = Math.Min(Min[0], point.X);
        Max[0] = Math.Max(Max[0], point.X);
        Min[1] = Math.Min(Min[1], point.Y);
        Max[1] = Math.Max(Max[1], point.Y);
        Min[2] = Math.Min(Min[2], point.Z);
        Max[2] = Math.Max(Max[2], point.Z);
    }

    public void AddPoint(Point3D point, AxisFlags axisFlags)
    {
        if (axisFlags.HasFlag(AxisFlags.X))
        {
            Min[0] = Math.Min(Min[0], point.X);
            Max[0] = Math.Max(Max[0], point.X);
        }
        if (axisFlags.HasFlag(AxisFlags.Y))
        {
            Min[1] = Math.Min(Min[1], point.Y);
            Max[1] = Math.Max(Max[1], point.Y);
        }
        if (axisFlags.HasFlag(AxisFlags.Z))
        {
            Min[2] = Math.Min(Min[2], point.Z);
            Max[2] = Math.Max(Max[2], point.Z);
        }
    }

    public void AddBoundingBox(GcodeBoundingBox bbox)
    {
        AddPoint(bbox.Min[0], bbox.Min[1], bbox.Min[2]);
        AddPoint(bbox.Max[0], bbox.Max[1], bbox.Max[2]);
    }
}
