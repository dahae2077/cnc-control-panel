/*
 * GCThreadingMotion.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;
using System.Xml.Serialization;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G76 threading canned cycle with pass, taper, and depth parameters.
/// </summary>
public class GCThreadingMotion : AxisCommand3IJK
{
    public GCThreadingMotion()
    { }

    public GCThreadingMotion(Commands command, uint lnr, double p, double[] values,
                             AxisFlags axisFlags, double[] ijkValues, IJKFlags ijkFlags,
                             double[] optvals, ThreadingFlags threadingFlags,
                             int spindle, bool blockDelete)
        : base(command, lnr, values, axisFlags, ijkValues, ijkFlags, blockDelete)
    {
        P = p;
        ThreadingFlags = threadingFlags;
        Array.Copy(optvals, OptionValues, 5);

        switch ((uint)L)
        {
            case 1: ThreadTaper = ThreadTaper.Entry; break;
            case 2: ThreadTaper = ThreadTaper.Exit; break;
            case 3: ThreadTaper = ThreadTaper.Both; break;
            default: ThreadTaper = ThreadTaper.None; break;
        }

        if (ThreadTaper == ThreadTaper.None)
            E = 0d;

        if (!ThreadingFlags.HasFlag(ThreadingFlags.R))
            R = 1d;
    }

    [XmlIgnore]
    private double[] OptionValues { get; set; } = new double[5];
    public ThreadingFlags ThreadingFlags { get; set; }
    public ThreadTaper ThreadTaper { get; set; }
    public int Spindle { get; set; }
    public double P { get; set; }

    public double R { get => OptionValues[0]; set => OptionValues[0] = value; }
    public double Q { get => OptionValues[1]; set => OptionValues[1] = value; }
    public double H { get => OptionValues[2]; set => OptionValues[2] = value; }
    public double E { get => OptionValues[3]; set => OptionValues[3] = value; }
    public double L { get => OptionValues[4]; set => OptionValues[4] = value; }

    [XmlIgnore] public double Pitch => P;
    [XmlIgnore] public double CutDirection => I > 0d ? 1d : -1d;
    [XmlIgnore] public double Peak => Math.Abs(I);
    [XmlIgnore] public double InitialDepth => J;
    [XmlIgnore] public double Depth => K;
    [XmlIgnore] public double DepthDegression => R;
    [XmlIgnore] public double InfeedAngle => Q;
    [XmlIgnore] public uint SpringPasses => (uint)H;
    [XmlIgnore] public double TaperLength => E;

    public double CalculateDOC(uint pass)
    {
        return InitialDepth * Math.Pow((double)pass, 1d / R);
    }

    public new string ToString()
    {
        string options = string.Empty;

        foreach (int i in ThreadingFlags.ToIndices())
            options += ((ThreadingFlags)(1 << i)).ToString() + OptionValues[i].ToInvariantString();

        return base.ToString()
             + string.Format("P{0}K{1}", P.ToInvariantString(), K.ToInvariantString())
             + options
             + (Spindle >= 0 ? "$" + Spindle.ToString() : "");
    }
}
