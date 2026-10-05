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

    /// <summary>
    /// Tool number a block selects (<c>T1 M6</c>, <c>M6 T1</c>), or 0 when it names none.
    /// </summary>
    /// <remarks>
    /// A manual tool change prompt shows it: the block that parks the machine is the only place the
    /// program says which tool the operator has to load. A <c>T</c> inside a comment is not a tool
    /// word, and one without digits (<c>TOOL</c>) is not either.
    /// </remarks>
    public static int ToolNumber(string? line)
    {
        if (string.IsNullOrEmpty(line))
            return 0;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];

            // A comment is not code: "(T9)" and ";T9" select nothing.
            if (c == ';' || c == '(')
                break;

            if (c != 'T' && c != 't')
                continue;

            int start = i + 1;
            int end = start;

            while (end < line.Length && char.IsAsciiDigit(line[end]))
                end++;

            if (end > start && int.TryParse(line.AsSpan(start, end - start), out int tool))
                return tool;
        }

        return 0;
    }
}
