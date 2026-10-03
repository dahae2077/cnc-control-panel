/*
 * GCDistanceMode.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G90/G91 absolute/incremental distance mode.
/// </summary>
public class GCDistanceMode : GCodeToken
{
    public GCDistanceMode()
    { }

    public GCDistanceMode(Commands command, uint lnr, bool blockDelete)
        : base(command, lnr, blockDelete)
    { }

    public GCDistanceMode(uint lnr, DistanceMode distanceMode, bool blockDelete)
        : base(distanceMode == DistanceMode.Absolute ? Commands.G90 : Commands.G91, lnr, blockDelete)
    { }

    public DistanceMode DistanceMode => Command == Commands.G90
        ? DistanceMode.Absolute : DistanceMode.Incremental;
}
