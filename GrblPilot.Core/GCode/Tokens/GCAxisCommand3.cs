/*
 * GCAxisCommand3.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;
using System.Xml.Serialization;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Base token for commands carrying up to 3 axis values (X, Y, Z).
/// </summary>
public class GCAxisCommand3 : GCodeToken
{
    public GCAxisCommand3()
    { }

    public GCAxisCommand3(Commands command, uint lnr, double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        Array.Copy(values, Values, 3);
        AxisFlags = axisFlags;
    }

    [XmlIgnore]
    public double[] Values { get; set; } = new double[3];

    public AxisFlags AxisFlags { get; set; }

    public double X { get { return Values[0]; } set { Values[0] = value; } }
    public double Y { get { return Values[1]; } set { Values[1] = value; } }
    public double Z { get { return Values[2]; } set { Values[2] = value; } }

    public new string ToString()
    {
        string s = base.ToString();

        foreach (int i in AxisFlags.ToIndices())
            s += GCodeTokenHelper.AxisIndexToLetter(i) + Values[i].ToInvariantString();

        return s;
    }
}
