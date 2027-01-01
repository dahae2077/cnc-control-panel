/*
 * GCodeFormatter.cs - part of GrblPilot Core library
 *
 * Shared GCode formatter based on NIST RS274NGC v3 / LinuxCNC rules.
 * Used by both the NC program editor (on save/apply) and the MDI input box.
 * Preserves comments, bracketed expressions, named parameters, and Grbl '$'
 * system commands verbatim.
 */

using System.Text;

namespace GrblPilot.Core.GCode.Editing;

/// <summary>Result of formatting GCode text while tracking the caret position.</summary>
public readonly record struct GCodeFormatResult(string Text, int CaretIndex);

/// <summary>
/// Shared formatter for GCode documents and live MDI input according to
/// RS274NGC / LinuxCNC conventions.
/// </summary>
public static class GCodeFormatter
{
    /// <summary>
    /// Formats a full GCode document: trims each line, collapses repeated whitespace
    /// to a single space, inserts missing spaces between adjacent words and before
    /// comments, and uppercases GCode words outside protected segments.
    /// </summary>
    public static string Format(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var sb = new StringBuilder(text.Length + 16);
        int len = text.Length;
        int lineStart = 0;

        while (lineStart <= len)
        {
            int lineEnd = lineStart;
            while (lineEnd < len && text[lineEnd] != '\r' && text[lineEnd] != '\n')
                lineEnd++;

            FormatLine(text.AsSpan(lineStart, lineEnd - lineStart), sb);

            if (lineEnd >= len)
                break;

            // Preserve original newline sequence (\r\n, \n, or \r).
            if (text[lineEnd] == '\r' && lineEnd + 1 < len && text[lineEnd + 1] == '\n')
            {
                sb.Append("\r\n");
                lineStart = lineEnd + 2;
            }
            else
            {
                sb.Append(text[lineEnd]);
                lineStart = lineEnd + 1;
            }

            if (lineStart == len)
                break;
        }

        return sb.ToString();
    }

    /// <summary>
    /// Formats GCode text while tracking <paramref name="caretIndex"/> for live input (e.g. MDI).
    /// When <paramref name="preserveWhitespace"/> is true, existing spaces (including trailing
    /// spaces the user is currently typing) are kept intact while jammed words are separated
    /// and code words are uppercased outside protected segments.
    /// </summary>
    public static GCodeFormatResult FormatWithCaret(string? text, int caretIndex, bool preserveWhitespace = true)
    {
        if (string.IsNullOrEmpty(text))
            return new GCodeFormatResult(string.Empty, 0);

        if (!preserveWhitespace)
        {
            string normalized = Format(text);
            return new GCodeFormatResult(normalized, Math.Clamp(caretIndex, 0, normalized.Length));
        }

        int clampedCaret = Math.Clamp(caretIndex, 0, text.Length);
        var sb = new StringBuilder(text.Length + 8);
        int newCaret = clampedCaret;

        int i = 0;
        int len = text.Length;
        bool atLineStart = true;
        bool inParenComment = false;
        bool inSemicolonComment = false;
        bool inSystemCommand = false;
        bool inNamedParam = false;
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
                inNamedParam = false;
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

            if (inNamedParam)
            {
                sb.Append(c);
                if (c == '>')
                    inNamedParam = false;
                i++;
                continue;
            }

            if (atLineStart && c == '$')
            {
                if (i + 2 < len && char.ToUpperInvariant(text[i + 1]) == 'J' && text[i + 2] == '=')
                {
                    sb.Append("$J=");
                    i += 3;
                    atLineStart = false;
                    continue;
                }

                inSystemCommand = true;
                atLineStart = false;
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

            if (c == '<' && sb.Length > 0 && sb[^1] == '#')
            {
                inNamedParam = true;
                atLineStart = false;
                sb.Append(c);
                i++;
                continue;
            }

            if (c == '(' || c == ';')
            {
                if (sb.Length > 0 && NeedsSpaceBeforeComment(sb))
                {
                    sb.Append(' ');
                    if (i < clampedCaret)
                        newCaret++;
                }
                inParenComment = c == '(';
                inSemicolonComment = c == ';';
                atLineStart = false;
                sb.Append(c);
                i++;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                // Collapse consecutive whitespace and drop leading whitespace outside protected segments.
                if (atLineStart || (sb.Length > 0 && sb[^1] is ' ' or '\r' or '\n'))
                {
                    if (i < clampedCaret)
                        newCaret--;
                    i++;
                    continue;
                }

                sb.Append(' ');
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

            if (char.IsAsciiLetter(c) && sb.Length > 0 && NeedsSpaceBeforeLetter(sb))
            {
                sb.Append(' ');
                if (i < clampedCaret)
                    newCaret++;
            }

            if (IsWordValueContinuation(c) && sb.Length >= 2 && sb[^1] == ' ' && EndsWithIncompleteWord(sb, sb.Length - 2, 0))
            {
                // Silently remove the space between an address letter (or its sign/dot) and its value
                // (e.g. "G0 X 0" -> "G0 X0", "G0 X -5" -> "G0 X-5").
                sb.Length -= 1;
                if (i <= clampedCaret)
                    newCaret--;
            }

            atLineStart = false;
            sb.Append(char.IsAsciiLetter(c) ? char.ToUpperInvariant(c) : c);
            i++;
        }

        string formatted = sb.ToString();
        return new GCodeFormatResult(formatted, Math.Clamp(newCaret, 0, formatted.Length));
    }

    private static void FormatLine(ReadOnlySpan<char> line, StringBuilder sb)
    {
        ReadOnlySpan<char> trimmed = line.Trim();
        if (trimmed.IsEmpty)
            return;

        // Grbl '$' system commands ($H, $X, $$, $100=250, $RST=*, etc.) are preserved verbatim,
        // except "$J=" whose GCode payload is formatted normally.
        int i = 0;
        if (trimmed[0] == '$')
        {
            if (trimmed.Length >= 3
                && char.ToUpperInvariant(trimmed[1]) == 'J'
                && trimmed[2] == '=')
            {
                sb.Append("$J=");
                i = 3;
                while (i < trimmed.Length && char.IsWhiteSpace(trimmed[i]))
                    i++;
            }
            else
            {
                sb.Append(trimmed);
                return;
            }
        }
        else if (trimmed[0] == '/')
        {
            sb.Append('/');
            i = 1;
            while (i < trimmed.Length && char.IsWhiteSpace(trimmed[i]))
                i++;
        }

        int lineOutStart = sb.Length;
        bool inParenComment = false;
        bool inSemicolonComment = false;
        bool inNamedParam = false;
        int bracketDepth = 0;
        bool pendingSpace = false;

        while (i < trimmed.Length)
        {
            char c = trimmed[i];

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

            if (inNamedParam)
            {
                sb.Append(c);
                if (c == '>')
                    inNamedParam = false;
                i++;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (sb.Length > lineOutStart)
                    pendingSpace = true;
                i++;
                continue;
            }

            if (c == '(' || c == ';')
            {
                if (sb.Length > lineOutStart && NeedsSpaceBeforeComment(sb))
                    sb.Append(' ');
                pendingSpace = false;
                inParenComment = c == '(';
                inSemicolonComment = c == ';';
                sb.Append(c);
                i++;
                continue;
            }

            if (c == '[')
            {
                if (pendingSpace)
                {
                    sb.Append(' ');
                    pendingSpace = false;
                }
                bracketDepth = 1;
                sb.Append(c);
                i++;
                continue;
            }

            if (c == '<' && sb.Length > lineOutStart && sb[^1] == '#')
            {
                pendingSpace = false;
                inNamedParam = true;
                sb.Append(c);
                i++;
                continue;
            }

            if (pendingSpace)
            {
                if (!IsWordValueContinuation(c) || !EndsWithIncompleteWord(sb, sb.Length - 1, lineOutStart))
                    sb.Append(' ');
                pendingSpace = false;
            }
            else if (char.IsAsciiLetter(c) && sb.Length > lineOutStart && NeedsSpaceBeforeLetter(sb))
            {
                sb.Append(' ');
            }

            sb.Append(char.IsAsciiLetter(c) ? char.ToUpperInvariant(c) : c);
            i++;
        }
    }

    private static bool IsWordValueContinuation(char c) =>
        char.IsAsciiDigit(c) || c is '+' or '-' or '.';

    private static bool EndsWithIncompleteWord(StringBuilder sb, int index, int minIndex)
    {
        int j = index;
        while (j >= minIndex && sb[j] is '+' or '-' or '.')
            j--;

        return j >= minIndex && char.IsAsciiLetter(sb[j]);
    }

    private static bool NeedsSpaceBeforeLetter(StringBuilder sb)
    {
        char prev = sb[^1];
        return char.IsAsciiDigit(prev)
               || prev == '.'
               || prev == ']'
               || prev == ')'
               || char.IsAsciiLetter(prev);
    }

    private static bool NeedsSpaceBeforeComment(StringBuilder sb)
    {
        char prev = sb[^1];
        return !char.IsWhiteSpace(prev) && prev != '\r' && prev != '\n';
    }
}
