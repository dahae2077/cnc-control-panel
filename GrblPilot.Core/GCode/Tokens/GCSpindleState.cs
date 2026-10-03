/*
 * GCSpindleState.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for M3/M4/M5 spindle direction/stop.
/// </summary>
public class GCSpindleState : GCodeToken
{
    public GCSpindleState()
    { }

    public GCSpindleState(uint lnr, SpindleState spindleState, int spindle, bool blockDelete)
        : base(spindleState == SpindleState.Off ? Commands.M5
             : (spindleState == SpindleState.CW ? Commands.M3 : Commands.M4),
               lnr, blockDelete)
    {
        Spindle = spindle;
        SpindleState = spindleState;
    }

    public int Spindle { get; set; }
    public SpindleState SpindleState { get; set; }

    public new string ToString()
    {
        return Command.ToString() + (Spindle >= -1 ? "$" + Spindle.ToString() : "");
    }
}
