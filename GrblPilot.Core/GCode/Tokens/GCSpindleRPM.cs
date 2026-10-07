/*
 * GCSpindleRPM.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for spindle speed (S word).
/// </summary>
public class GCSpindleRPM : GCodeToken
{
    public GCSpindleRPM()
    { }

    public GCSpindleRPM(Commands command, uint lnr, double spindleRPM, int spindle, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        Spindle = spindle;
        SpindleRPM = spindleRPM;
    }

    public int Spindle { get; set; }
    public double SpindleRPM { get; set; }

    public new string ToString()
    {
        return "S" + SpindleRPM.ToInvariantString()
             + (Spindle >= 0 ? "$" + Spindle.ToString() : "");
    }
}
