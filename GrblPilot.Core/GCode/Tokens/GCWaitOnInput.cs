/*
 * GCWaitOnInput.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Utilities;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for M66 wait-on-input (P, E, L, Q).
/// </summary>
public class GCWaitOnInput : GCodeToken
{
    public GCWaitOnInput()
    { }

    public GCWaitOnInput(uint lnr, int p, int e, uint l, double q, bool blockDelete)
        : base(Commands.M66, lnr, blockDelete)
    {
        P = p;
        E = e;
        L = l;
        Q = q;
    }

    public int P { get; set; }
    public int E { get; set; }
    public uint L { get; set; }
    public double Q { get; set; }
    public InputWaitMode InputWaitMode => (InputWaitMode)L;

    public new string ToString()
    {
        return base.ToString()
             + (P == -1 ? "" : "P" + P)
             + (E == -1 ? "" : "E" + E)
             + "L" + L + "Q" + Q.ToInvariantString();
    }
}
