/*
 * GCCoolantState.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for M7/M8/M9 coolant control.
/// </summary>
public class GCCoolantState : GCodeToken
{
    public GCCoolantState()
    { }

    public GCCoolantState(uint lnr, CoolantState coolantState, bool blockDelete)
        : base(coolantState.HasFlag(CoolantState.Flood) ? Commands.M8
             : (coolantState.HasFlag(CoolantState.Mist) ? Commands.M7 : Commands.M9),
               lnr, blockDelete)
    {
        CoolantState = coolantState;
    }

    public CoolantState CoolantState { get; set; }
}
