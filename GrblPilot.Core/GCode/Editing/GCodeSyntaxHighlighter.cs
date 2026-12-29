/*
 * GCodeSyntaxHighlighter.cs - part of GrblPilot Core library
 *
 * Lightweight, lossless syntax tokenizer for GCode / GrblHAL MDI lines.
 * Concatenating all emitted spans reproduces the input string verbatim so
 * UI overlays align character-for-character with an editable TextBox.
 */

namespace GrblPilot.Core.GCode.Editing;

/// <summary>Syntax classification for a slice of a GCode / GrblHAL command line.</summary>
public enum GCodeSyntaxKind
{
    Plain,
    GCode,
    MCode,
    AxisX,
    AxisY,
    AxisZ,
    AxisA,
    AxisB,
    AxisC,
    AxisOther,
    Parameter,
    Number,
    SystemCommand,
    Variable,
    Comment,
    Operator,
    Unknown
}

/// <summary>A contiguous slice of the input text with a single <see cref="GCodeSyntaxKind"/>.</summary>
public readonly record struct GCodeSyntaxSpan(int Start, int Length, GCodeSyntaxKind Kind);

/// <summary>
/// Splits a single GCode / GrblHAL line (or multi-line text) into contiguous, non-overlapping
/// <see cref="GCodeSyntaxSpan"/> segments covering every character of the input.
/// </summary>
public static class GCodeSyntaxHighlighter
{
    public static IReadOnlyList<GCodeSyntaxSpan> Tokenize(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return [];

        var spans = new List<GCodeSyntaxSpan>(16);
        int i = 0;
        int len = text.Length;
        bool atLineStart = true;

        while (i < len)
        {
            char c = text[i];

            // Line breaks reset line-start context.
            if (c is '\r' or '\n')
            {
                int start = i;
                while (i < len && text[i] is '\r' or '\n')
                    i++;
                Append(spans, start, i - start, GCodeSyntaxKind.Plain);
                atLineStart = true;
                continue;
            }

            // Horizontal whitespace.
            if (char.IsWhiteSpace(c))
            {
                int start = i;
                while (i < len && text[i] is not ('\r' or '\n') && char.IsWhiteSpace(text[i]))
                    i++;
                Append(spans, start, i - start, GCodeSyntaxKind.Plain);
                continue;
            }

            // Block delete '/' at start of line.
            if (atLineStart && c == '/')
            {
                Append(spans, i, 1, GCodeSyntaxKind.Comment);
                i++;
                atLineStart = false;
                continue;
            }

            // Semicolon comment: runs to end of line.
            if (c == ';')
            {
                int start = i;
                while (i < len && text[i] is not ('\r' or '\n'))
                    i++;
                Append(spans, start, i - start, GCodeSyntaxKind.Comment);
                atLineStart = false;
                continue;
            }

            // Parenthesised comment: runs to closing ')' or end of line.
            if (c == '(')
            {
                int start = i;
                i++;
                while (i < len && text[i] is not (')' or '\r' or '\n'))
                    i++;
                if (i < len && text[i] == ')')
                    i++;
                Append(spans, start, i - start, GCodeSyntaxKind.Comment);
                atLineStart = false;
                continue;
            }

            // Grbl system command at start of line ($H, $X, $$, $100=250, $J=...).
            if (atLineStart && c == '$')
            {
                int start = i;
                i++;
                while (i < len && text[i] is not ('=' or '\r' or '\n') && !char.IsWhiteSpace(text[i]))
                    i++;
                Append(spans, start, i - start, GCodeSyntaxKind.SystemCommand);
                atLineStart = false;
                continue;
            }

            atLineStart = false;

            // Parameter / variable (#100, #<name>).
            if (c == '#')
            {
                int start = i;
                i++;
                if (i < len && text[i] == '<')
                {
                    i++;
                    while (i < len && text[i] is not ('>' or '\r' or '\n'))
                        i++;
                    if (i < len && text[i] == '>')
                        i++;
                }
                else
                {
                    while (i < len && char.IsAsciiDigit(text[i]))
                        i++;
                }
                Append(spans, start, i - start, GCodeSyntaxKind.Variable);
                continue;
            }

            // G/M command word: keep the letter and its immediate numeric code together (e.g. G38.2, M30).
            char upper = char.ToUpperInvariant(c);
            if (upper is 'G' or 'M')
            {
                var kind = upper == 'G' ? GCodeSyntaxKind.GCode : GCodeSyntaxKind.MCode;
                int start = i;
                i++;
                int numEnd = ScanNumber(text, i, allowSign: false);
                i = numEnd;
                Append(spans, start, i - start, kind);
                continue;
            }

            // Axis letter word: highlight letter with axis identity color, number separately.
            if (TryGetAxisKind(upper, out var axisKind))
            {
                Append(spans, i, 1, axisKind);
                i++;
                continue;
            }

            // Known parameter / address letters (F, S, T, H, D, I, J, K, P, Q, R, L, N, O, E).
            if (IsParameterLetter(upper))
            {
                Append(spans, i, 1, GCodeSyntaxKind.Parameter);
                i++;
                continue;
            }

            // Numeric literal (including leading +/- sign when immediately followed by digit or dot).
            if (char.IsAsciiDigit(c) || c == '.' || (c is '+' or '-' && i + 1 < len && (char.IsAsciiDigit(text[i + 1]) || text[i + 1] == '.')))
            {
                int start = i;
                i = ScanNumber(text, i, allowSign: true);
                Append(spans, start, i - start, GCodeSyntaxKind.Number);
                continue;
            }

            // Operators and brackets.
            if (c is '=' or '+' or '-' or '*' or '/' or '[' or ']' or ',')
            {
                Append(spans, i, 1, GCodeSyntaxKind.Operator);
                i++;
                continue;
            }

            // Anything else (unknown ASCII letter or non-ASCII text).
            Append(spans, i, 1, GCodeSyntaxKind.Unknown);
            i++;
        }

        return spans;
    }

    private static int ScanNumber(string text, int start, bool allowSign)
    {
        int i = start;
        int len = text.Length;

        if (allowSign && i < len && text[i] is '+' or '-')
            i++;

        bool seenDot = false;
        while (i < len)
        {
            char c = text[i];
            if (char.IsAsciiDigit(c))
            {
                i++;
            }
            else if (c == '.' && !seenDot)
            {
                seenDot = true;
                i++;
            }
            else
            {
                break;
            }
        }

        return i;
    }

    private static bool TryGetAxisKind(char upper, out GCodeSyntaxKind kind)
    {
        kind = upper switch
        {
            'X' => GCodeSyntaxKind.AxisX,
            'Y' => GCodeSyntaxKind.AxisY,
            'Z' => GCodeSyntaxKind.AxisZ,
            'A' => GCodeSyntaxKind.AxisA,
            'B' => GCodeSyntaxKind.AxisB,
            'C' => GCodeSyntaxKind.AxisC,
            'U' or 'V' or 'W' => GCodeSyntaxKind.AxisOther,
            _ => GCodeSyntaxKind.Plain
        };
        return kind != GCodeSyntaxKind.Plain;
    }

    private static bool IsParameterLetter(char upper) =>
        upper is 'D' or 'E' or 'F' or 'H' or 'I' or 'J' or 'K'
            or 'L' or 'N' or 'O' or 'P' or 'Q' or 'R' or 'S' or 'T';

    private static void Append(List<GCodeSyntaxSpan> spans, int start, int length, GCodeSyntaxKind kind)
    {
        if (length <= 0)
            return;

        if (spans.Count > 0 && spans[^1].Kind == kind && spans[^1].Start + spans[^1].Length == start)
        {
            var prev = spans[^1];
            spans[^1] = prev with { Length = prev.Length + length };
            return;
        }

        spans.Add(new GCodeSyntaxSpan(start, length, kind));
    }
}
