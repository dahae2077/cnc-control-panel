/*
 * GCIJKMode.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for G90.1/G91.1 arc IJK absolute/incremental mode.
/// </summary>
public class GCIJKMode : GCodeToken
{
    public GCIJKMode()
    { }

    public GCIJKMode(Commands command, uint lnr, bool blockDelete)
        : base(command, lnr, blockDelete)
    { }

    public IJKMode IJKMode => Command == Commands.G90_1
        ? IJKMode.Absolute : IJKMode.Incremental;
}
