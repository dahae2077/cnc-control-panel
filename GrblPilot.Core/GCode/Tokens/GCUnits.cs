/*
 * GCUnits.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G20/G21 units (imperial / metric).
/// </summary>
public class GCUnits : GCodeToken
{
    public GCUnits()
    { }

    public GCUnits(Commands command, uint lnr, bool blockDelete)
        : base(command, lnr, blockDelete)
    { }

    public bool Imperial => Command == Commands.G20;
    public bool Metric => Command == Commands.G21;
}
