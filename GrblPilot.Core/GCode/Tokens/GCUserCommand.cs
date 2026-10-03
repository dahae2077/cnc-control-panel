/*
 * GCUserCommand.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for user-defined M-codes with P and Q parameters.
/// </summary>
public class GCUserMCommand : GCodeToken
{
    public GCUserMCommand()
    { }

    public GCUserMCommand(uint lnr, uint mCode, double p, double q, bool blockDelete)
        : base(Commands.UserMCommand, lnr, blockDelete)
    {
        M = mCode;
        P = p;
        Q = q;
    }

    public uint M { get; set; }
    public double P { get; set; }
    public double Q { get; set; }

    public new string ToString()
    {
        return "M" + M
             + (double.IsNaN(P) ? "" : "P" + P.ToInvariantString())
             + (double.IsNaN(Q) ? "" : "Q" + Q.ToInvariantString());
    }
}
