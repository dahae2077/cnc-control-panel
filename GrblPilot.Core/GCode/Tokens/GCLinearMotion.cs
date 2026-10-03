/*
 * GCLinearMotion.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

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

/// <summary>
/// Absolute linear motion with an explicit motion command reference.
/// </summary>
public class GCAbsLinearMotion : GCAxisCommand9
{
    public GCAbsLinearMotion()
    { }

    public GCAbsLinearMotion(Commands command, Commands motion, uint lnr,
                             double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    {
        Motion = motion;
    }

    public Commands Motion { get; private set; }

    public new string ToString()
    {
        return base.ToString();
    }
}
