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
using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Parsing;

/// <summary>
/// Result of the first-pass tokenization of a single GCode line.
/// Contains raw word values and flags before modal interpretation.
/// </summary>
public class TokenizeResult
{
    /// <summary>The raw letter-word values extracted from the line.</summary>
    public GCValues Values { get; init; } = new();

    /// <summary>Which letter-words were present.</summary>
    public WordFlags Flags { get; init; } = WordFlags.None;

    /// <summary>True if this line is a comment-only line.</summary>
    public bool IsComment { get; init; }

    /// <summary>Comment text (including parentheses), if any.</summary>
    public string? CommentText { get; init; }

    /// <summary>Error message if tokenization failed.</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>True if the line starts with '/' (block delete).</summary>
    public bool BlockDelete { get; init; }

    /// <summary>The modal groups activated by G/M codes in this block.</summary>
    public ModalGroups ModalGroups { get; init; }

    /// <summary>Axis flags derived from axis words present.</summary>
    public AxisFlags AxisWords { get; init; }

    /// <summary>IJK flags derived from I/J/K words present.</summary>
    public IJKFlags IJKWords { get; init; }

    // ── Convenience ──────────────────────────────────────────────

    public bool HasWord(WordFlags flag) => Flags.HasFlag(flag);
    /// <summary>
    /// The G and M words of the block, each paired with the modal group it was
    /// classified into and mapped to <see cref="Commands"/>. Several non-modal
    /// commands can share a group, so this is a list rather than one value per group.
    /// </summary>
    public List<(ModalGroups Group, Commands Command)> Words { get; init; } = new();

    public bool HasModalGroup(ModalGroups group) => ModalGroups.HasFlag(group);
}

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
        var values = new GCValues();
        WordFlags wordFlags = WordFlags.None;
        AxisFlags axisWords = AxisFlags.None;
        IJKFlags ijkWords = IJKFlags.None;
        ModalGroups modalGroups = ModalGroups.None;
            var words = new List<(ModalGroups Group, Commands Command)>();
        string comment = string.Empty;

        string block = TrimBlock(line);

        // Empty / ignore lines
        if (block.Length == 0)
        {
            return new TokenizeResult { Values = values, Flags = wordFlags };
        }

        // Comment-only line: starts with ;
        if (block[0] == ';')
        {
            return new TokenizeResult
            {
                Values = values,
                Flags = wordFlags,
                IsComment = true,
                CommentText = block
            };
        }

        // Ignore special characters at start
        if (IgnoreChars.Contains(block[0]) && block[0] != '(')
        {
            return new TokenizeResult { Values = values, Flags = wordFlags };
        }

        // Block delete
        bool blockDelete = block[0] == '/';
        int pos = blockDelete ? 1 : 0;

        // Parenthesised comment (entire line is a comment)
        if (block[0] == '(' && block.LastIndexOf(')') == block.Length - 1 &&
            !IsMessage(block))
        {
            return new TokenizeResult
            {
                Values = values,
                Flags = wordFlags,
                IsComment = true,
                CommentText = block,
                BlockDelete = blockDelete
            };
        }

        values.Clear();

        // ── Main scanning loop ──────────────────────────────────
        while (pos < block.Length)
        {
            WordFlags wordFlag = WordFlags.None;
            ModalGroups modalGroup = ModalGroups.None;

            if (block[pos] == ' ')
            {
                pos++;
                continue;
            }

            if (char.ToUpperInvariant(block[pos]) == 'G')
            {
                int ppos = pos++;
                if (!TryReadParameter(block, ref pos, out double value, out string? exprErr))
                    return new TokenizeResult { ErrorMessage = exprErr ?? "Bad expression in G-code", Values = values, Flags = wordFlags };

                int fv = (int)Math.Round((value - Math.Floor(value)) * 10.0, 0);
                int iv = (int)Math.Floor(value);

                switch (iv)
                {
                    case 0: case 1: case 2: case 3: case 5:
                        modalGroup = ModalGroups.G1;
                        break;
                    case 4:
                        modalGroup = ModalGroups.G0;
                        break;
                    case 10:
                        modalGroup = ModalGroups.G0;
                        break;
                    case 28:
                        modalGroup = ModalGroups.G0;
                        break;
                    case 30:
                        modalGroup = ModalGroups.G0;
                        break;
                    case 92:
                        modalGroup = ModalGroups.G0;
                        break;
                    case 7: case 8:
                        modalGroup = ModalGroups.G15;
                        break;
                    case 17: case 18: case 19:
                        modalGroup = ModalGroups.G2;
                        break;
                    case 20: case 21:
                        modalGroup = ModalGroups.G6;
                        break;
                    case 33: case 76:
                        modalGroup = ModalGroups.G1;
                        break;
                    case 38:
                        modalGroup = ModalGroups.G1;
                        break;
                    case 40:
                        modalGroup = ModalGroups.G7;
                        break;
                    case 43: case 49:
                        modalGroup = ModalGroups.G8;
                        break;
                    case 50: case 51:
                        modalGroup = ModalGroups.G11;
                        break;
                    case 53:
                        modalGroup = ModalGroups.G0;
                        break;
                    case 54: case 55: case 56: case 57: case 58: case 59:
                        modalGroup = ModalGroups.G12;
                        break;
                    case 61: case 64:
                        modalGroup = ModalGroups.G13;
                        break;
                    case 65:
                        modalGroup = ModalGroups.G0;
                        break;
                    case 68: case 69:
                        modalGroup = ModalGroups.G16;
                        break;
                    case 80:
                        modalGroup = ModalGroups.G1;
                        break;
                    case 73: case 81: case 82: case 83:
                    case 84: case 85: case 86: case 89:
                        modalGroup = ModalGroups.G1;
                        break;
                    case 90:
                        modalGroup = fv == 0 ? ModalGroups.G3 : ModalGroups.G4;
                        break;
                    case 91:
                        modalGroup = fv == 0 ? ModalGroups.G3 : ModalGroups.G4;
                        break;
                    case 93: case 94: case 95:
                        modalGroup = ModalGroups.G5;
                        break;
                    case 96: case 97:
                        modalGroup = ModalGroups.G14;
                        break;
                    case 98: case 99:
                        modalGroup = ModalGroups.G10;
                        break;
                    default:
                        return new TokenizeResult { ErrorMessage = $"Unsupported G-code: G{iv}", Values = values, Flags = wordFlags };
                }

                words.Add((modalGroup, MapWord('G', iv, fv)));
                wordFlag = WordFlags.G;
            }
            else if (char.ToUpperInvariant(block[pos]) == 'M')
            {
                int ppos = pos++;
                if (!TryReadParameter(block, ref pos, out double value, out string? exprErr))
                    return new TokenizeResult { ErrorMessage = exprErr ?? "Bad expression in M-code", Values = values, Flags = wordFlags };

                int fv = (int)Math.Round((value - Math.Floor(value)) * 10.0, 0);
                int iv = (int)Math.Floor(value);

                // If we're inside a G65 macro call, M becomes a word value
                if (modalGroups.HasFlag(ModalGroups.G0))
                {
                    // Check if this is G65
                }

                switch (iv)
                {
                    case 0: case 1: case 2: case 30:
                        modalGroup = ModalGroups.M4;
                        break;
                    case 3: case 4: case 5:
                        modalGroup = ModalGroups.M7;
                        break;
                    case 6:
                        modalGroup = ModalGroups.M6;
                        break;
                    case 7: case 8: case 9:
                        modalGroup = ModalGroups.M8;
                        break;
                    case 48: case 49: case 50: case 51: case 52: case 53: case 56:
                        modalGroup = ModalGroups.M9;
                        break;
                    case 61:
                        modalGroup = ModalGroups.M6;
                        break;
                    case 62: case 63: case 64: case 65: case 66: case 67: case 68:
                        modalGroup = ModalGroups.M10;
                        break;
                    default:
                        modalGroup = ModalGroups.M10;
                        break;
                }

                words.Add((modalGroup, MapWord('M', iv, fv)));
                wordFlag = WordFlags.M;
                values.M = value;
            }
            else if (block[pos] == '(')
            {
                _exprEval.ReadComment(block, ref pos, out comment);
                continue;
            }
            else if (block[pos] == '#')
            {
                // Parameter assignment — skip for now, parser handles it
                _exprEval.ReadSetParameter(block, ref pos);
                continue;
            }
            else if (block[pos] == ';')
            {
                // Rest of line is a comment
                pos = block.Length;
                continue;
            }
            else
            {
                // ── Letter-word values ──────────────────────────
                int ppos = pos++;
                if (!TryReadParameter(block, ref pos, out double value, out string? exprErr))
                    return new TokenizeResult { ErrorMessage = exprErr ?? $"Bad expression near '{block[ppos]}'", Values = values, Flags = wordFlags };

                switch (char.ToUpperInvariant(block[ppos]))
                {
                    case 'D': values.D = value; wordFlag = WordFlags.D; break;
                    case 'E': values.E = value; wordFlag = WordFlags.E; break;
                    case 'F': values.F = value; wordFlag = WordFlags.F; break;
                    case 'H': values.H = (int)value; wordFlag = WordFlags.H; break;
                    case 'I': values.I = value; wordFlag = WordFlags.I; ijkWords |= IJKFlags.I; break;
                    case 'J': values.J = value; wordFlag = WordFlags.J; ijkWords |= IJKFlags.J; break;
                    case 'K': values.K = value; wordFlag = WordFlags.K; ijkWords |= IJKFlags.K; break;
                    case 'L': values.L = (int)value; wordFlag = WordFlags.L; break;
                    case 'N': values.K = value; values.N = (uint)value; wordFlag = WordFlags.N; break;
                    case 'O': values.O = (int)value; wordFlag = WordFlags.O; break;
                    case 'P': values.P = value; wordFlag = WordFlags.P; break;
                    case 'Q': values.Q = value; wordFlag = WordFlags.Q; break;
                    case 'R': values.R = value; wordFlag = WordFlags.R; break;
                    case 'S': values.S = value; wordFlag = WordFlags.S; break;
                    case 'T': values.T = (int)value; wordFlag = WordFlags.T; break;
                    case 'X': values.X = value; wordFlag = WordFlags.X; axisWords |= AxisFlags.X; break;
                    case 'Y': values.Y = value; wordFlag = WordFlags.Y; axisWords |= AxisFlags.Y; break;
                    case 'Z': values.Z = value; wordFlag = WordFlags.Z; axisWords |= AxisFlags.Z; break;
                    case 'A': values.A = value; wordFlag = WordFlags.A; axisWords |= AxisFlags.A; break;
                    case 'B': values.B = value; wordFlag = WordFlags.B; axisWords |= AxisFlags.B; break;
                    case 'C': values.C = value; wordFlag = WordFlags.C; axisWords |= AxisFlags.C; break;
                    case 'U': values.U = value; wordFlag = WordFlags.U; axisWords |= AxisFlags.U; break;
                    case 'V': values.V = value; wordFlag = WordFlags.V; axisWords |= AxisFlags.V; break;
                    case 'W': values.W = value; wordFlag = WordFlags.W; axisWords |= AxisFlags.W; break;
                    case '$': values.Dollar = (int)value; wordFlag = WordFlags.Dollar; break;
                    default:
                        return new TokenizeResult { ErrorMessage = $"Unknown word: '{block[ppos]}'", Values = values, Flags = wordFlags };
                }
            }

            // ── Check for repeated words ────────────────────────
            // G and M are exempt: a block may carry several of them as long as they belong to
            // different modal groups, which is what `G90 G0 X10` or `M3 M8` do. Two codes from
            // the same group are still rejected by the modal-group check below.
            if (wordFlag != WordFlags.None && wordFlag != WordFlags.G && wordFlag != WordFlags.M
                && wordFlags.HasFlag(wordFlag))
            {
                return new TokenizeResult { ErrorMessage = $"Repeated word: {wordFlag}", Values = values, Flags = wordFlags };
            }
            wordFlags |= wordFlag;

            // ── Check for modal group conflicts ─────────────────
            if (modalGroup != ModalGroups.None && modalGroups.HasFlag(modalGroup))
            {
                return new TokenizeResult { ErrorMessage = $"Modal group conflict in block", Values = values, Flags = wordFlags };
            }
            modalGroups |= modalGroup;
        }

        return new TokenizeResult
        {
            Words = words,
            Values = values,
            Flags = wordFlags,
            IsComment = false,
            CommentText = comment.Length > 0 ? comment : null,
            BlockDelete = blockDelete,
            ModalGroups = modalGroups,
            AxisWords = axisWords,
            IJKWords = ijkWords
        };
    }

    // ── Helpers ─────────────────────────────────────────────────

    private bool TryReadParameter(string line, ref int pos, out double value, out string? error)
    {
        error = null;
        var status = _exprEval.ReadParameter(line, ref pos, out value);
        if (status == OpStatus.OK)
            return true;
        error = _exprEval.LastError ?? status.ToString();
        return false;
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
    /// Map a raw G/M word to its <see cref="Commands"/> value. Fractional words use
    /// the enum's underscore form, e.g. G38 + .2 -> G38_2 and G59 + .1 -> G59_1.
    /// </summary>
    private static Commands MapWord(char letter, int value, int fraction)
    {
        string name = fraction == 0 ? $"{letter}{value}" : $"{letter}{value}_{fraction}";
        return Enum.TryParse<Commands>(name, out var command) ? command : Commands.Undefined;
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
