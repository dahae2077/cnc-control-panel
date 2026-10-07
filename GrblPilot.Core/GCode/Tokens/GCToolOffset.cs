/*
 * GCToolOffset.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G43.1 / G43.2 dynamic tool-length offsets with axis values.
/// </summary>
public class GCToolOffsets : GCAxisCommand3
{
    public GCToolOffsets()
    { }

    public GCToolOffsets(Commands cmd, uint lnr, double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(cmd, lnr, values, axisFlags, blockDelete)
    { }

    public new string ToString()
    {
        return base.ToString();
    }
}
