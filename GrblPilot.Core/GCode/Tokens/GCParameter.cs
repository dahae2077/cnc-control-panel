/*
 * GCParameter.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for NGC named-parameter assignments.
/// </summary>
public class GCParameter : GCodeToken
{
    public GCParameter()
    { }

    public GCParameter(Commands command, uint lnr, string expression, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        Expression = expression;
    }

    public string Expression { get; private set; } = string.Empty;

    public new string ToString()
    {
        return Expression;
    }
}
