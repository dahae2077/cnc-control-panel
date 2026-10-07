/*
 * GCMacroCall.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Token for a G65 macro call with P (program number), L (repeat count), and axis values.
/// </summary>
public class GCMacroCall : GCodeToken
{
    public GCMacroCall()
    { }

    public GCMacroCall(Commands command, uint lnr, uint macroId, uint repeats,
                       double[] values, bool blockDelete)
        : base(command, lnr, blockDelete)
    {
        P = macroId;
        L = repeats;
        Values = values;
    }

    public uint L { get; set; }
    public uint P { get; set; }
    public double[]? Values { get; set; }

    public new string ToString()
    {
        return base.ToString() + "P" + P
             + (L > 1 ? "L" + L : string.Empty)
             + GCodeTokenHelper.ParametersToString(Values!);
    }
}
