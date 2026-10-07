/*
 * GCComment.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for GCode comments: ( ... ) or ; ...
/// </summary>
public class GCComment : GCodeToken
{
    public GCComment()
    { }

    public GCComment(Commands command, uint lnr, string comment, bool blockDelete = false)
        : base(command, lnr, blockDelete)
    {
        Comment = comment.Length == 0 || comment[0] == '(' || comment[0] == ';'
            ? comment : "(" + comment + ")";
    }

    public string Comment { get; set; } = string.Empty;

    public new string ToString()
    {
        return Comment;
    }
}
