/*
 * GCDwell.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G4 dwell with P (seconds).
/// </summary>
public class GCDwell : GCodeToken
{
    public GCDwell()
    { }

    public GCDwell(uint lnr, double delay, bool blockDelete)
        : base(Commands.G4, lnr, blockDelete)
    {
        Delay = delay;
    }

    public double Delay { get; set; }

    public new string ToString()
    {
        return base.ToString() + "P" + Delay.ToInvariantString();
    }
}
