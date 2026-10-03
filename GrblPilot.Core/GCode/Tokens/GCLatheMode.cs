/*
 * GCLatheMode.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G7/G8 lathe diameter/radius mode.
/// </summary>
public class GCLatheMode : GCodeToken
{
    public GCLatheMode()
    { }

    public GCLatheMode(Commands command, uint lnr, bool blockDelete)
        : base(command, lnr, blockDelete)
    { }

    public LatheMode LatheMode => Command == Commands.G7
        ? LatheMode.Diameter : LatheMode.Radius;
}
