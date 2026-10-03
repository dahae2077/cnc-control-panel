/*
 * GCProgramFlow.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for O-word flow-control expressions (IF, WHILE, DO, SUB, etc.).
/// </summary>
public class GCFlowControl : GCodeToken
{
    public GCFlowControl()
    { }

    public GCFlowControl(Commands command, uint lnr, uint o, FlowControl flowControl,
                         string expression, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        O = o;
        FlowControl = flowControl;
        Expression = expression;
    }

    public uint O { get; private set; }
    public FlowControl FlowControl { get; private set; }
    public string Expression { get; private set; } = string.Empty;

    public new string ToString()
    {
        return base.ToString() + "o" + O
             + FlowControl.ToString().ToLower() + Expression;
    }
}
