/*
 * GCodeTokenHelper.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Grbl;
using GrblPilot.Core.Utilities;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Static helpers referenced across GCode token classes.
/// </summary>
public static class GCodeTokenHelper
{
    /// <summary>Mapping from axis index to AxisFlags.</summary>
    public static readonly AxisFlags[] AxisFlag =
    {
        AxisFlags.X, AxisFlags.Y, AxisFlags.Z,
        AxisFlags.A, AxisFlags.B, AxisFlags.C,
        AxisFlags.U, AxisFlags.V, AxisFlags.W
    };

    /// <summary>Mapping from IJK index to IJKFlags.</summary>
    public static readonly IJKFlags[] IjkFlag = { IJKFlags.I, IJKFlags.J, IJKFlags.K };

    /// <summary>Return the axis letter for the given index, e.g. 0 → "X".</summary>
    public static string AxisIndexToLetter(int index)
    {
        return GrblConstants.AXISLETTERS.Substring(index, 1);
    }

    /// <summary>
    /// Format a double[] of parameter values as word letters (A-Z).
    /// Used by GCMacroCall.ToString().
    /// </summary>
    public static string ParametersToString(double[] values)
    {
        const string words = "ABCDEFHIJKMQRSTUVWXYZ";
        string s = string.Empty;

        for (int i = 0; i < values.Length && i < words.Length; i++)
        {
            if (!double.IsNaN(values[i]))
                s += words.Substring(i, 1) + values[i].ToInvariantString();
        }

        return s;
    }
}
