/*
 * GCodeUtils.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.GCode;

/// <summary>
/// General GCode utility functions.
/// </summary>
public static class GCodeUtils
{
    /// <summary>
    /// Strip spaces from a GCode line, preserving spaces inside (MSG,...) comments.
    /// </summary>
    public static string StripSpaces(string line)
    {
        string s;
        bool skip = true;

        s = line.ToUpper();

        if (s.Contains("(MSG,"))
        {
            s = "";
            foreach (char c in line)
            {
                switch (c)
                {
                    case '(':
                        s += c;
                        skip = false;
                        break;
                    case ')':
                        skip = true;
                        s += c;
                        break;
                    case ' ':
                        if (!skip)
                            s += c;
                        break;
                    default:
                        s += c;
                        break;
                }
            }
        }

        return s;
    }
}
