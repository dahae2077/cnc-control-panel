/*
 * GCodeAutoSpacer.cs - part of GrblPilot Core library
 *
 * Inserts spaces between adjacent GCode words while preserving comments,
 * bracketed expressions, parameter references, and Grbl '$' system commands.
 */

using System.Text;

namespace GrblPilot.Core.GCode.Editing;

/// <summary>Result of applying automatic spacing to an MDI input string.</summary>
public readonly record struct AutoSpaceResult(string Text, int CaretIndex);

/// <summary>
/// Automatically inserts single spaces between jammed GCode words (for example
/// <c>G0X10Y20F500</c> → <c>G0 X10 Y20 F500</c>) while keeping comments,
/// expressions (<c>[...]</c>), variables (<c>#100</c>), and Grbl system commands
/// (<c>$H</c>, <c>$100=250</c>) intact.
/// </summary>
public static class GCodeAutoSpacer
{
    public static AutoSpaceResult Format(string? text, int caretIndex)
    {
        if (string.IsNullOrEmpty(text))
            return new AutoSpaceResult(string.Empty, 0);

        int clampedCaret = Math.Clamp(caretIndex, 0, text.Length);
        var sb = new StringBuilder(text.Length + 8);
        int newCaret = clampedCaret;

        int i = 0;
        int len = text.Length;
        bool atLineStart = true;
        bool inParenComment = false;
        bool inSemicolonComment = false;
        bool inSystemCommand = false; // e.g. $H, $100=250 (not $J= payload)
        int bracketDepth = 0;

        while (i < len)
        {
            char c = text[i];

            if (c is '\r' or '\n')
            {
                sb.Append(c);
                atLineStart = true;
                inParenComment = false;
                inSemicolonComment = false;
                inSystemCommand = false;
                bracketDepth = 0;
                i++;
                continue;
            }

            if (inSemicolonComment)
            {
                sb.Append(c);
                i++;
                continue;
            }

            if (inParenComment)
            {
                sb.Append(c);
                if (c == ')')
                    inParenComment = false;
                i++;
                continue;
            }

            if (inSystemCommand)
            {
                sb.Append(c);
                i++;
                continue;
            }

            // Detect Grbl system commands at start of line.
            if (atLineStart && c == '$')
            {
                // Keep "$J=" intact and auto-space the GCode payload that follows it.
                if (i + 2 < len && char.ToUpperInvariant(text[i + 1]) == 'J' && text[i + 2] == '=')
                {
                    sb.Append(text, i, 3);
                    i += 3;
                    atLineStart = false;
                    continue;
                }

                // Other '$' commands ($H, $X, $$, $100=250, $RST=*, etc.) are left verbatim.
                inSystemCommand = true;
                atLineStart = false;
                sb.Append(c);
                i++;
                continue;
            }

            if (bracketDepth > 0)
            {
                if (c == '[')
                    bracketDepth++;
                else if (c == ']')
                    bracketDepth--;
                sb.Append(c);
                i++;
                continue;
            }

            if (c == '[')
            {
                bracketDepth = 1;
                atLineStart = false;
                sb.Append(c);
                i++;
                continue;
            }

            if (c == '(')
            {
                if (NeedsSpaceBeforeComment(sb))
                {
                    sb.Append(' ');
                    if (i < clampedCaret)
                        newCaret++;
                }
                inParenComment = true;
                atLineStart = false;
                sb.Append(c);
                i++;
                continue;
            }

            if (c == ';')
            {
                if (NeedsSpaceBeforeComment(sb))
                {
                    sb.Append(' ');
                    if (i < clampedCaret)
                        newCaret++;
                }
                inSemicolonComment = true;
                atLineStart = false;
                sb.Append(c);
                i++;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                sb.Append(c);
                i++;
                continue;
            }

            if (atLineStart && c == '/')
            {
                sb.Append(c);
                atLineStart = false;
                i++;
                continue;
            }

            if (char.IsAsciiLetter(c) && NeedsSpaceBeforeLetter(sb))
            {
                sb.Append(' ');
                if (i < clampedCaret)
                    newCaret++;
            }

            atLineStart = false;
            sb.Append(c);
            i++;
        }

        string formatted = sb.ToString();
        return formatted.Length == text.Length
            ? new AutoSpaceResult(text, clampedCaret)
            : new AutoSpaceResult(formatted, Math.Clamp(newCaret, 0, formatted.Length));
    }

    private static bool NeedsSpaceBeforeLetter(StringBuilder sb)
    {
        if (sb.Length == 0)
            return false;

        char prev = sb[^1];
        // Insert a space when the previous char ends a preceding GCode word or value.
        return char.IsAsciiDigit(prev)
               || prev == '.'
               || prev == ']'
               || prev == ')'
               || char.IsAsciiLetter(prev);
    }

    private static bool NeedsSpaceBeforeComment(StringBuilder sb)
    {
        if (sb.Length == 0)
            return false;

        char prev = sb[^1];
        return !char.IsWhiteSpace(prev) && prev != '\r' && prev != '\n';
    }
}
