/*
 * GCFeedRate.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for the feed rate (F word).
/// </summary>
public class GCFeedrate : GCodeToken
{
    public GCFeedrate()
    { }

    public GCFeedrate(Commands command, uint lnr, double feedrate, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        Feedrate = feedrate;
    }

    public GCFeedrate(uint lnr, double feedrate, bool blockDelete)
        : base(Commands.Feedrate, lnr, blockDelete)
    {
        Feedrate = feedrate;
    }

    public double Feedrate { get; set; }

    public new string ToString()
    {
        return "F" + Feedrate.ToInvariantString();
    }
}
