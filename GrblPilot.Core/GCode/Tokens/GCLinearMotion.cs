/*
 * GCLinearMotion.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G0 (rapid) and G1 (linear feed) moves.
/// </summary>
public class GCLinearMotion : GCAxisCommand9
{
    public GCLinearMotion()
    { }

    public GCLinearMotion(Commands command, uint lnr, double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    { }

    public new string ToString()
    {
        return base.ToString();
    }
}

