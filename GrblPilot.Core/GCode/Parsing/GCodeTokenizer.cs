/*
 * GCodeTokenizer.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Derived from CNC Core GCodeParser.cs ParseBlock word-level parsing.
 */

/*
Copyright (c) 2019-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Text;
using GrblPilot.Core.Expressions;

namespace GrblPilot.Core.GCode.Parsing;

/// <summary>
/// First-pass GCode tokenizer: converts a single line of GCode text
/// into raw <see cref="GCValues"/> and <see cref="WordFlags"/>,
/// while also identifying modal groups and recognised commands.
///
/// This mirrors the word-scanning loop in the original ParseBlock
/// but does NOT build <see cref="GCodeToken"/> objects or update
/// modal state — those responsibilities belong to <see cref="GCodeParser"/>.
/// </summary>
public class GCodeTokenizer
{
    private static readonly char[] IgnoreChars = { '$', '!', '~', '?', ';' };

    private readonly INGCExpressionEvaluator _exprEval;

    public GCodeTokenizer(INGCExpressionEvaluator exprEval)
    {
        _exprEval = exprEval ?? throw new ArgumentNullException(nameof(exprEval));
    }

    /// <summary>
    /// Tokenize a single line of GCode text.
    /// </summary>
    /// <param name="line">The raw GCode line.</param>
    /// <param name="modalState">Current modal state (used to determine units, etc.).</param>
    /// <returns>A <see cref="TokenizeResult"/> with the parsed values and flags.</returns>
    public TokenizeResult Tokenize(string line, GCodeModalState modalState)
    {
        string block = TrimBlock(line);

        // A line that carries no word to read at all ends here — it is empty, it starts with a
        // character the scan ignores, or it is a whole-line comment.
        return WithoutWords(block) ?? new GCodeWordScanner(block, _exprEval).Scan();
    }

    /// <summary>
    /// Result for a line whose content is not worth scanning, or <c>null</c> when the line has
    /// to be read word by word. A comment-only line is reported as such; anything else returns
    /// an empty result, which the parser treats as "nothing in this block".
    /// </summary>
    private static TokenizeResult? WithoutWords(string block)
    {
        if (block.Length == 0)
            return new TokenizeResult { Values = new GCValues(), Flags = WordFlags.None };

        // Comment-only line: starts with ;
        if (block[0] == ';')
            return new TokenizeResult
            {
                Values = new GCValues(),
                Flags = WordFlags.None,
                IsComment = true,
                CommentText = block
            };

        // Ignore special characters at start
        if (IgnoreChars.Contains(block[0]) && block[0] != '(')
            return new TokenizeResult { Values = new GCValues(), Flags = WordFlags.None };

        // Parenthesised comment (entire line is a comment)
        if (block[0] == '(' && block.LastIndexOf(')') == block.Length - 1 &&
            !IsMessage(block))
        {
            return new TokenizeResult
            {
                Values = new GCValues(),
                Flags = WordFlags.None,
                IsComment = true,
                CommentText = block
            };
        }

        return null;
    }

    /// <summary>
    /// Trim spaces but preserve content inside parentheses.
    /// </summary>
    private static string TrimBlock(string block)
    {
        bool inComment = false, keep = false;
        StringBuilder sb = new StringBuilder();

        foreach (char c in block)
        {
            switch (c)
            {
                case '\t':
                case ' ':
                    if (inComment || keep)
                        sb.Append(' ');
                    break;

                case '(':
                    inComment = true;
                    sb.Append(c);
                    break;

                case ')':
                    inComment = false;
                    sb.Append(c);
                    break;

                case ';':
                    keep = true;
                    sb.Append(c);
                    break;

                default:
                    sb.Append(c);
                    break;
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Returns true if the block is a message-like comment (MSG, PRINT, DEBUG, ABORT).
    /// </summary>
    private static bool IsMessage(string block)
    {
        block = block.ToUpperInvariant();
        return block.StartsWith("(MSG,") ||
               block.StartsWith("(PRINT,") ||
               block.StartsWith("(DEBUG,") ||
               block.StartsWith("(ABORT,");
    }
}
