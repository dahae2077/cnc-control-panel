/*
 * GCAnalogOutput.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for M67/M68 analog output (E index, Q value).
/// </summary>
public class GCAnalogOutput : GCodeToken
{
    public GCAnalogOutput()
    { }

    public GCAnalogOutput(Commands command, uint lnr, uint e, double q, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        E = e;
        Q = q;
    }

    public uint E { get; set; }
    public double Q { get; set; }

    public new string ToString()
    {
        return base.ToString() + "E" + E + "Q" + Q.ToInvariantString();
    }
}
