/*
 * GCScaling.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G50/G51 coordinate scaling.
/// </summary>
public class GCScaling : GCAxisCommand9
{
    public GCScaling()
    { }

    public GCScaling(Commands command, uint lnr, double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(command, lnr, values, axisFlags, blockDelete)
    { }

    public new string ToString()
    {
        return Command == Commands.G50 ? Command.ToString() : base.ToString();
    }
}
