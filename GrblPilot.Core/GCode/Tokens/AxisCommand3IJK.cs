/*
 * AxisCommand3IJK.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;
using System.Xml.Serialization;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// GCAxisCommand3 with IJK arc-center offset values.
/// </summary>
public class AxisCommand3IJK : GCAxisCommand3
{
    public AxisCommand3IJK()
    { }

    public AxisCommand3IJK(Commands command, uint lnr, double[] values, AxisFlags axisFlags,
                           double[] ijkValues, IJKFlags ijkFlags, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    {
        Array.Copy(ijkValues, IJKvalues, 3);
        IjkFlags = ijkFlags;
    }

    public IJKFlags IjkFlags { get; set; }

    [XmlIgnore]
    public double[] IJKvalues { get; set; } = new double[3];

    public double I { get { return IJKvalues[0]; } set { IJKvalues[0] = value; } }
    public double J { get { return IJKvalues[1]; } set { IJKvalues[1] = value; } }
    public double K { get { return IJKvalues[2]; } set { IJKvalues[2] = value; } }

    public new string ToString()
    {
        string s = base.ToString();

        foreach (int i in IjkFlags.ToIndices())
            s += ((IJKFlags)(1 << i)).ToString() + IJKvalues[i].ToInvariantString();

        return s;
    }
}
