/*
 * GCDigitalOutput.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for M62–M65, M67–M68 digital output control (P word).
/// </summary>
public class GCDigitalOutput : GCodeToken
{
    public GCDigitalOutput()
    { }

    public GCDigitalOutput(Commands command, uint lnr, uint p, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        P = p;
    }

    public uint P { get; set; }

    public new string ToString()
    {
        return base.ToString() + "P" + P;
    }
}
