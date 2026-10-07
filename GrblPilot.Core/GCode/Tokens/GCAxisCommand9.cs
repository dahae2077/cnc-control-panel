/*
 * GCAxisCommand9.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;
using System.Xml.Serialization;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Base token for commands carrying up to 9 axis values (X, Y, Z, A, B, C, U, V, W).
/// </summary>
public class GCAxisCommand9 : GCodeToken
{
    public GCAxisCommand9()
    { }

    public GCAxisCommand9(Commands command, uint lnr, double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        Array.Copy(values, Values, values.Length);
        AxisFlags = axisFlags;
    }

    [XmlIgnore]
    public double[] Values { get; set; } = new double[9];

    public AxisFlags AxisFlags { get; set; }

    public double X { get { return Values[0]; } set { Values[0] = value; } }
    public double Y { get { return Values[1]; } set { Values[1] = value; } }
    public double Z { get { return Values[2]; } set { Values[2] = value; } }
    public double A { get { return Values[3]; } set { Values[3] = value; } }
    public double B { get { return Values[4]; } set { Values[4] = value; } }
    public double C { get { return Values[5]; } set { Values[5] = value; } }
    public double U { get { return Values[6]; } set { Values[6] = value; } }
    public double V { get { return Values[7]; } set { Values[7] = value; } }
    public double W { get { return Values[8]; } set { Values[8] = value; } }

    /// <summary>
    /// Compute bounding box for this axis move (used in Lathe UVW mode).
    /// </summary>
    public GcodeBoundingBox GetBoundingBox(Plane plane, double[] start, bool isRelative = false)
    {
        GcodeBoundingBox bbox = new GcodeBoundingBox();

        bbox.AddPoint(plane, start[0], start[1], start[2]);

        var end = (double[])start.Clone();

        if (AxisFlags.HasFlag(AxisFlags.X))
            end[0] = isRelative ? start[0] + X : X;
        if (AxisFlags.HasFlag(AxisFlags.Y))
            end[1] = isRelative ? start[1] + Y : Y;
        if (AxisFlags.HasFlag(AxisFlags.Z))
            end[2] = isRelative ? start[2] + Z : Z;

        // Lathe UVW mode is not available in Core; always skip.
        // if (GrblInfo.LatheUVWModeEnabled) { ... }

        bbox.AddPoint(plane, end[0], end[1], end[2]);
        bbox.Conclude();

        return bbox;
    }

    public new string ToString()
    {
        string s = base.ToString();

        foreach (int i in AxisFlags.ToIndices())
            s += GCodeTokenHelper.AxisIndexToLetter(i) + Values[i].ToInvariantString();

        return s;
    }
}
