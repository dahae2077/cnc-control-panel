/*
 * GCToolOffset.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for a tool length offset block: G43 names the tool whose offset applies (its H word),
/// G43.1/G43.2 carry the offset itself in axis words.
/// </summary>
public class GCToolOffsets : GCAxisCommand3
{
    public GCToolOffsets()
    { }

    public GCToolOffsets(Commands cmd, uint lnr, double[] values, AxisFlags axisFlags, bool blockDelete)
        : base(cmd, lnr, values, axisFlags, blockDelete)
    { }

    /// <summary>
    /// H word of a G43 block — the tool whose length offset the table holds. Zero when the block
    /// names none, which applies no offset.
    /// </summary>
    public int H { get; init; }

    public new string ToString()
    {
        return base.ToString();
    }
}
