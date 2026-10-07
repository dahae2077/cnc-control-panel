/*
 * GCodeToken.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using System.Xml.Serialization;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Abstract base class for all GCode token types.
/// </summary>
public class GCodeToken
{
    public uint LineNumber { get; set; }
    public Commands Command { get; set; }
    public bool BlockDelete { get; set; }

    public GCodeToken()
    {
        Command = Commands.Undefined;
    }

    public GCodeToken(Commands command, uint lnr, bool blockDelete)
    {
        Command = command;
        LineNumber = lnr;
        BlockDelete = blockDelete;
    }

    public new string ToString()
    {
        return Command.ToString().Replace('_', '.');
    }
}
