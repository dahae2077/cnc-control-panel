/*
 * GCFeedRate.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for feed rate (F word) and G93/G94/G95 feed-rate mode selection.
/// </summary>

// ---- F word value ----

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

// ---- G93 / G94 / G95 mode ----

public class GCFeedRateMode : GCodeToken
{
    public GCFeedRateMode()
    { }

    public GCFeedRateMode(Commands command, uint lnr, bool blockDelete)
        : base(command, lnr, blockDelete)
    { }

    public GCFeedRateMode(uint lnr, FeedRateMode feedRateMode, bool blockDelete)
        : base(feedRateMode == FeedRateMode.UnitsPerMin ? Commands.G94
             : (feedRateMode == FeedRateMode.InverseTime ? Commands.G93 : Commands.G95),
               lnr, blockDelete)
    { }

    public FeedRateMode FeedRateMode => Command == Commands.G94
        ? FeedRateMode.UnitsPerMin
        : (Command == Commands.G93 ? FeedRateMode.InverseTime : FeedRateMode.UnitsPerRev);
}
