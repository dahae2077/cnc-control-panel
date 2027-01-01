/*
 * GCodeMdiInputValidator.cs - part of GrblPilot Core library
 *
 * Keystroke-level validator for the MDI input box. Rejects invalid characters
 * and illegal token transitions as the operator types (e.g. consecutive spaces,
 * leading spaces, non-GCode characters outside comments, double decimals,
 * signs on G/M/N words, unmatched closing brackets, and stray '$'/'?').
 * Incomplete prefixes (e.g. "G", "G0 ", "G0X", "G0 X-", "X.") remain allowed
 * so typing flows naturally while GCodeFormatter inserts spacing immediately.
 */

namespace GrblPilot.Core.GCode.Editing;

/// <summary>
/// Validates candidate edits for the live MDI command input box.
/// </summary>
public static class GCodeMdiInputValidator
{
    /// <summary>
    /// Returns <c>true</c> if replacing <c>[selectionStart, selectionStart + selectionLength)</c>
    /// in <paramref name="currentText"/> with <paramref name="insertedText"/> yields a valid
    /// in-progress MDI command line.
    /// </summary>
    public static bool CanInsert(string? currentText, int selectionStart, int selectionLength, string? insertedText)
    {
        if (string.IsNullOrEmpty(insertedText))
            return true;

        string current = currentText ?? string.Empty;
        int start = Math.Clamp(selectionStart, 0, current.Length);
        int length = Math.Clamp(selectionLength, 0, current.Length - start);

        string candidate = string.Concat(
            current.AsSpan(0, start),
            insertedText,
            current.AsSpan(start + length));

        return IsValidLiveText(candidate);
    }

    /// <summary>
    /// Returns <c>true</c> if <paramref name="text"/> is a valid in-progress (possibly incomplete)
    /// MDI input string. Multi-line text is validated line by line.
    /// </summary>
    public static bool IsValidLiveText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return true;

        int len = text.Length;
        int lineStart = 0;

        for (int i = 0; i <= len; i++)
        {
            if (i == len || text[i] is '\r' or '\n')
            {
                ReadOnlySpan<char> line = text.AsSpan(lineStart, i - lineStart);
                if (!IsValidLiveLine(line))
                    return false;

                if (i < len && text[i] == '\r' && i + 1 < len && text[i + 1] == '\n')
                    i++;

                lineStart = i + 1;
            }
        }

        return true;
    }

    private static bool IsValidLiveLine(ReadOnlySpan<char> line)
    {
        int len = line.Length;
        if (len == 0)
            return true;

        if (len > GCodeDocumentValidator.MaxLineLength)
            return false;

        // Disallow leading whitespace outside comments.
        if (line[0] is ' ' or '\t')
            return false;

        // Reject tab characters in MDI lines.
        for (int t = 0; t < len; t++)
        {
            if (line[t] == '\t')
                return false;
        }

        // Real-time status query '?' is only allowed alone at the start of a line.
        if (line[0] == '?')
            return len == 1;

        int i = 0;

        // Grbl system command starting with '$'.
        if (line[0] == '$')
        {
            // "$J=" carries a GCode payload — validate the payload with live GCode rules.
            if (len >= 3 && char.ToUpperInvariant(line[1]) == 'J' && line[2] == '=')
            {
                ReadOnlySpan<char> payload = line[3..];
                if (payload.Length > 0 && payload[0] == ' ')
                    return false;
                return IsValidGCodePayload(payload);
            }

            // Other '$' commands allow printable ASCII without consecutive spaces.
            bool prevSpace = false;
            for (int k = 1; k < len; k++)
            {
                char ch = line[k];
                if (ch is < ' ' or > '~')
                    return false;
                if (ch == ' ')
                {
                    if (prevSpace)
                        return false;
                    prevSpace = true;
                }
                else
                {
                    prevSpace = false;
                }
            }
            return true;
        }

        // Program delimiter '%' at start of line.
        if (line[0] == '%')
            return len == 1;

        // Optional block delete '/' at start of line.
        if (line[0] == '/')
        {
            i = 1;
            if (i < len && line[i] == ' ')
                return false;
            return IsValidGCodePayload(line[i..]);
        }

        return IsValidGCodePayload(line);
    }

    private static bool IsValidGCodePayload(ReadOnlySpan<char> text)
    {
        int len = text.Length;
        int i = 0;

        bool inParenComment = false;
        bool inSemicolonComment = false;
        bool inNamedParam = false;
        int bracketDepth = 0;
        bool prevWasSpace = false;

        // Current word value state (outside comments/brackets/parameters).
        bool inWordValue = false;
        char currentWord = '\0';
        bool wordHasSign = false;
        bool wordHasDigit = false;
        bool wordHasDot = false;

        // Standalone parameter assignment state (e.g. #100=10 or #<var>=10).
        bool inParamNumber = false;
        bool inParamRhs = false;
        bool rhsHasSign = false;
        bool rhsHasDot = false;

        while (i < len)
        {
            char c = text[i];

            if (inSemicolonComment)
            {
                // Allow printable characters (including Korean) in comments; forbid control chars.
                if (char.IsControl(c))
                    return false;
                i++;
                continue;
            }

            if (inParenComment)
            {
                if (char.IsControl(c) || c == '(')
                    return false; // No nested '(' in RS274NGC comments.
                if (c == ')')
                    inParenComment = false;
                i++;
                continue;
            }

            if (inNamedParam)
            {
                if (c == '>')
                {
                    inNamedParam = false;
                }
                else if (!char.IsAsciiLetterOrDigit(c) && c != '_')
                {
                    return false;
                }
                i++;
                continue;
            }

            if (bracketDepth > 0)
            {
                if (c == '[')
                {
                    bracketDepth++;
                    prevWasSpace = false;
                    i++;
                    continue;
                }
                if (c == ']')
                {
                    bracketDepth--;
                    prevWasSpace = false;
                    i++;
                    continue;
                }
                if (c == ' ')
                {
                    if (prevWasSpace)
                        return false;
                    prevWasSpace = true;
                    i++;
                    continue;
                }
                if (c == '#' && i + 1 < len && text[i + 1] == '<')
                {
                    inNamedParam = true;
                    prevWasSpace = false;
                    i += 2;
                    continue;
                }
                if (char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-' or '*' or '/' or '#' or '<' or '>' or '=')
                {
                    prevWasSpace = false;
                    i++;
                    continue;
                }
                return false;
            }

            // Consecutive spaces are always forbidden outside comments.
            if (c == ' ')
            {
                if (prevWasSpace)
                    return false;

                prevWasSpace = true;
                // Keep an incomplete word open across a single space (e.g. "G0 X 0", "G0 X -5")
                // so live formatting can silently remove the space instead of rejecting the digit.
                if (!inWordValue || wordHasDigit)
                {
                    inWordValue = false;
                    currentWord = '\0';
                    wordHasSign = false;
                    wordHasDigit = false;
                    wordHasDot = false;
                }
                inParamNumber = false;
                rhsHasSign = false;
                rhsHasDot = false;
                i++;
                continue;
            }

            // Comment openers.
            if (c == '(')
            {
                inParenComment = true;
                prevWasSpace = false;
                inWordValue = false;
                currentWord = '\0';
                inParamNumber = false;
                inParamRhs = false;
                i++;
                continue;
            }

            if (c == ';')
            {
                inSemicolonComment = true;
                prevWasSpace = false;
                i++;
                continue;
            }

            // Orphan closing comment parenthesis or bracket.
            if (c is ')' or ']')
                return false;

            // Bracketed expression start.
            if (c == '[')
            {
                bracketDepth = 1;
                prevWasSpace = false;
                inWordValue = false;
                currentWord = '\0';
                inParamNumber = false;
                rhsHasSign = false;
                rhsHasDot = false;
                i++;
                continue;
            }

            // Parameter reference or assignment (#100, #<name>).
            if (c == '#')
            {
                prevWasSpace = false;
                inWordValue = false;
                currentWord = '\0';
                if (i + 1 < len && text[i + 1] == '<')
                {
                    inNamedParam = true;
                    inParamNumber = false;
                    i += 2;
                }
                else
                {
                    inParamNumber = true;
                    i++;
                }
                continue;
            }

            // Parameter assignment '=' (only after '#' parameter).
            if (c == '=')
            {
                if (!inParamNumber && !(i > 0 && text[i - 1] == '>'))
                    return false;
                inParamNumber = false;
                inParamRhs = true;
                rhsHasSign = false;
                rhsHasDot = false;
                prevWasSpace = false;
                i++;
                continue;
            }

            // Parameter number digits.
            if (inParamNumber)
            {
                if (char.IsAsciiDigit(c))
                {
                    prevWasSpace = false;
                    i++;
                    continue;
                }
                return false;
            }

            // Right-hand side of a parameter assignment (e.g. #100 = -5.2).
            if (inParamRhs)
            {
                if (char.IsAsciiDigit(c))
                {
                    prevWasSpace = false;
                    i++;
                    continue;
                }
                if (c == '.' && !rhsHasDot)
                {
                    rhsHasDot = true;
                    prevWasSpace = false;
                    i++;
                    continue;
                }
                if (c is '+' or '-' && !rhsHasSign)
                {
                    rhsHasSign = true;
                    prevWasSpace = false;
                    i++;
                    continue;
                }
                if (c is '*' or '/')
                {
                    rhsHasSign = false;
                    rhsHasDot = false;
                    prevWasSpace = false;
                    i++;
                    continue;
                }
                // Anything else ends the RHS and is parsed as normal GCode below.
                inParamRhs = false;
                rhsHasSign = false;
                rhsHasDot = false;
            }

            // GCode address letters (ASCII A-Z).
            if (char.IsAsciiLetter(c))
            {
                // Forbid bare consecutive letters with no value (e.g. "GX"),
                // while allowing "G0X" (wordHasDigit/wordHasDot true) so auto-spacing turns it into "G0 X".
                if (inWordValue && !wordHasDigit && !wordHasDot)
                    return false;

                currentWord = char.ToUpperInvariant(c);
                inWordValue = true;
                wordHasSign = false;
                wordHasDigit = false;
                wordHasDot = false;
                prevWasSpace = false;
                i++;
                continue;
            }

            // Sign (+/-) directly after an address letter (not allowed on G, M, or N).
            if (c is '+' or '-')
            {
                if (!inWordValue || wordHasSign || wordHasDigit || wordHasDot)
                    return false;
                if (currentWord is 'G' or 'M' or 'N')
                    return false;

                wordHasSign = true;
                prevWasSpace = false;
                i++;
                continue;
            }

            // Decimal point inside a word value (at most one, not allowed on N).
            if (c == '.')
            {
                if (!inWordValue || wordHasDot || currentWord == 'N')
                    return false;

                wordHasDot = true;
                prevWasSpace = false;
                i++;
                continue;
            }

            // Digit inside a word value.
            if (char.IsAsciiDigit(c))
            {
                if (!inWordValue)
                    return false; // Orphan digit without an address letter.

                wordHasDigit = true;
                prevWasSpace = false;
                i++;
                continue;
            }

            // Everything else (Korean outside comments, stray symbols, etc.) is rejected.
            return false;
        }

        return true;
    }
}
