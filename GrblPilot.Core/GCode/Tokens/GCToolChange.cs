/*
 * GCToolChange.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for T (tool select).  M6 tool-change uses a plain GCodeToken.
/// </summary>
public class GCToolSelect : GCodeToken
{
    public GCToolSelect()
    { }

    public GCToolSelect(Commands command, uint lnr, int tool, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        Tool = tool;
    }

    public int Tool { get; set; }

    public new string ToString()
    {
        return "T" + Tool.ToString();
    }
}
