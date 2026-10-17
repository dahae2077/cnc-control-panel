/*
 * GCodeWordScanner.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Word-by-word scan of a single GCode block for GCodeTokenizer.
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

using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Parsing;

/// <summary>
/// Reads one block word by word, folding each word into the block's own flags, modal groups and
/// values. Lives for a single block: <see cref="GCodeTokenizer"/> hands it an already trimmed
/// line and takes the <see cref="TokenizeResult"/> back.
/// </summary>
internal sealed class GCodeWordScanner
{
    private readonly string _block;
    private readonly INGCExpressionEvaluator _exprEval;
    private readonly bool _blockDelete;
    private readonly GCValues _values = new();
    private readonly List<(ModalGroups Group, Commands Command)> _words = new();

    private WordFlags _wordFlags;
    private AxisFlags _axisWords;
    private IJKFlags _ijkWords;
    private ModalGroups _modalGroups;
    private string _comment = string.Empty;
    private string? _error;
    private int _pos;

    /// <param name="block">The block to read, with its surrounding spaces already trimmed.</param>
    /// <param name="exprEval">Evaluator that reads a word value from a position in the line.</param>
    internal GCodeWordScanner(string block, INGCExpressionEvaluator exprEval)
    {
        _block = block;
        _exprEval = exprEval;

        // Block delete
        _blockDelete = block[0] == '/';
        _pos = _blockDelete ? 1 : 0;
    }

    /// <summary>
    /// Read every word of the block and report what was in it, or the reason the block cannot be
    /// read — the words up to that point are reported with it, as they always have been.
    /// </summary>
    internal TokenizeResult Scan()
    {
        _values.Clear();

        while (_pos < _block.Length)
        {
            if (!ReadWord())
                return new TokenizeResult { ErrorMessage = _error, Values = _values, Flags = _wordFlags };
        }

        return new TokenizeResult
        {
            Words = _words,
            Values = _values,
            Flags = _wordFlags,
            IsComment = false,
            CommentText = _comment.Length > 0 ? _comment : null,
            BlockDelete = _blockDelete,
            ModalGroups = _modalGroups,
            AxisWords = _axisWords,
            IJKWords = _ijkWords
        };
    }

    /// <summary>
    /// Read the next word — or step over a comment or a parameter assignment — and fold it into
    /// the block. Returns false when the block has to be rejected, with the reason in
    /// <see cref="_error"/>.
    /// </summary>
    private bool ReadWord()
    {
        if (_block[_pos] == ' ')
        {
            _pos++;
            return true;
        }

        char letter = char.ToUpperInvariant(_block[_pos]);

        if (letter == 'G')
            return ReadGWord();

        if (letter == 'M')
            return ReadMWord();

        if (TrySkipNonWord())
            return true;

        return ReadLetterWord();
    }

    /// <summary>Read the G word at the current position and fold it in as the block's G word.</summary>
    private bool ReadGWord()
    {
        _pos++;

        if (!TryReadParameter(out double value))
        {
            _error ??= "Bad expression in G-code";
            return false;
        }

        SplitWordValue(value, out int iv, out int fv);

        if (!TryGetGModalGroup(iv, fv, out ModalGroups modalGroup))
        {
            _error = $"Unsupported G-code: G{iv}";
            return false;
        }

        _words.Add((modalGroup, MapWord('G', iv, fv)));
        return FoldWord(WordFlags.G, modalGroup);
    }

    /// <summary>Read the M word at the current position and fold it in as the block's M word.</summary>
    private bool ReadMWord()
    {
        _pos++;

        if (!TryReadParameter(out double value))
        {
            _error ??= "Bad expression in M-code";
            return false;
        }

        SplitWordValue(value, out int iv, out int fv);

        ModalGroups modalGroup = MModalGroupOf(iv);
        _words.Add((modalGroup, MapWord('M', iv, fv)));
        _values.M = value;
        return FoldWord(WordFlags.M, modalGroup);
    }

    /// <summary>Read any other letter word (an axis, I/J/K, F, S, T, ...) and fold it in.</summary>
    private bool ReadLetterWord()
    {
        int ppos = _pos++;

        if (!TryReadParameter(out double value))
        {
            _error ??= $"Bad expression near '{_block[ppos]}'";
            return false;
        }

        char letter = char.ToUpperInvariant(_block[ppos]);

        if (!TryAssignLetterWord(letter, value, out WordFlags wordFlag))
        {
            _error = $"Unknown word: '{_block[ppos]}'";
            return false;
        }

        return FoldWord(wordFlag, ModalGroups.None);
    }

    /// <summary>
    /// Skip the content of the block that is not a word — a parenthesised comment, a parameter
    /// assignment, or the comment a ';' starts — and report whether it consumed something.
    /// </summary>
    private bool TrySkipNonWord()
    {
        switch (_block[_pos])
        {
            case '(':
                _exprEval.ReadComment(_block, ref _pos, out _comment);
                return true;

            case '#':
                // Parameter assignment — the parser evaluates it, this scan only steps over it.
                _exprEval.ReadSetParameter(_block, ref _pos);
                return true;

            case ';':
                // Rest of line is a comment
                _pos = _block.Length;
                return true;

            default:
                return false;
        }
    }

    // ── Folding words into the block ────────────────────────────

    /// <summary>
    /// Fold a word into the block's own flags and modal groups, or report how it conflicts
    /// with a word already read in this block.
    ///
    /// G and M are exempt from the repeated-word rule: a block may carry several of them as long
    /// as they belong to different modal groups, which is what `G90 G0 X10` or `M3 M8` do. Two
    /// codes from the same group are still rejected by the modal-group check.
    /// </summary>
    private bool FoldWord(WordFlags wordFlag, ModalGroups modalGroup)
    {
        if (wordFlag != WordFlags.None && wordFlag != WordFlags.G && wordFlag != WordFlags.M
            && _wordFlags.HasFlag(wordFlag))
        {
            _error = $"Repeated word: {wordFlag}";
            return false;
        }

        _wordFlags |= wordFlag;

        if (modalGroup != ModalGroups.None && _modalGroups.HasFlag(modalGroup))
        {
            _error = "Modal group conflict in block";
            return false;
        }

        _modalGroups |= modalGroup;
        return true;
    }

    /// <summary>
    /// Store a letter word's value and raise its flag. Returns false for a letter GCode has no
    /// word for.
    /// </summary>
    private bool TryAssignLetterWord(char letter, double value, out WordFlags wordFlag)
    {
        wordFlag = WordFlags.None;

        switch (letter)
        {
            case 'D': _values.D = value; wordFlag = WordFlags.D; break;
            case 'E': _values.E = value; wordFlag = WordFlags.E; break;
            case 'F': _values.F = value; wordFlag = WordFlags.F; break;
            case 'H': _values.H = (int)value; wordFlag = WordFlags.H; break;
            case 'I': _values.I = value; wordFlag = WordFlags.I; _ijkWords |= IJKFlags.I; break;
            case 'J': _values.J = value; wordFlag = WordFlags.J; _ijkWords |= IJKFlags.J; break;
            case 'K': _values.K = value; wordFlag = WordFlags.K; _ijkWords |= IJKFlags.K; break;
            case 'L': _values.L = (int)value; wordFlag = WordFlags.L; break;
            case 'N': _values.K = value; _values.N = (uint)value; wordFlag = WordFlags.N; break;
            case 'O': _values.O = (int)value; wordFlag = WordFlags.O; break;
            case 'P': _values.P = value; wordFlag = WordFlags.P; break;
            case 'Q': _values.Q = value; wordFlag = WordFlags.Q; break;
            case 'R': _values.R = value; wordFlag = WordFlags.R; break;
            case 'S': _values.S = value; wordFlag = WordFlags.S; break;
            case 'T': _values.T = (int)value; wordFlag = WordFlags.T; break;
            case 'X': _values.X = value; wordFlag = WordFlags.X; _axisWords |= AxisFlags.X; break;
            case 'Y': _values.Y = value; wordFlag = WordFlags.Y; _axisWords |= AxisFlags.Y; break;
            case 'Z': _values.Z = value; wordFlag = WordFlags.Z; _axisWords |= AxisFlags.Z; break;
            case 'A': _values.A = value; wordFlag = WordFlags.A; _axisWords |= AxisFlags.A; break;
            case 'B': _values.B = value; wordFlag = WordFlags.B; _axisWords |= AxisFlags.B; break;
            case 'C': _values.C = value; wordFlag = WordFlags.C; _axisWords |= AxisFlags.C; break;
            case 'U': _values.U = value; wordFlag = WordFlags.U; _axisWords |= AxisFlags.U; break;
            case 'V': _values.V = value; wordFlag = WordFlags.V; _axisWords |= AxisFlags.V; break;
            case 'W': _values.W = value; wordFlag = WordFlags.W; _axisWords |= AxisFlags.W; break;
            case '$': _values.Dollar = (int)value; wordFlag = WordFlags.Dollar; break;
            default:
                return false;
        }

        return true;
    }

    // ── Word classification ─────────────────────────────────────

    /// <summary>
    /// Modal group of the G word whose integer part is <paramref name="iv"/> and whose tenths
    /// are <paramref name="fv"/>, or false when the command is not supported.
    /// </summary>
    private static bool TryGetGModalGroup(int iv, int fv, out ModalGroups group)
    {
        // G90/G91 sit in one of two groups depending on the fraction: G90/G91 are the distance
        // mode, G90.1/G91.1 the arc IJK mode.
        if (iv is 90 or 91)
        {
            group = fv == 0 ? ModalGroups.G3 : ModalGroups.G4;
            return true;
        }

        return TryGetMotionGModalGroup(iv, out group) || TryGetSettingGModalGroup(iv, out group);
    }

    /// <summary>Modal group of the G words that program a move or a one-off (non-modal) command.</summary>
    private static bool TryGetMotionGModalGroup(int iv, out ModalGroups group)
    {
        switch (iv)
        {
            case 0: case 1: case 2: case 3: case 5:
            case 33: case 76:
            case 38:
            case 73: case 80: case 81: case 82: case 83:
            case 84: case 85: case 86: case 89:
                group = ModalGroups.G1;
                return true;

            case 4: case 10: case 28: case 30: case 53: case 65: case 92:
                group = ModalGroups.G0;
                return true;

            default:
                group = ModalGroups.None;
                return false;
        }
    }

    /// <summary>Modal group of the G words that select a mode or an offset.</summary>
    private static bool TryGetSettingGModalGroup(int iv, out ModalGroups group)
    {
        switch (iv)
        {
            case 7: case 8: group = ModalGroups.G15; return true;
            case 17: case 18: case 19: group = ModalGroups.G2; return true;
            case 20: case 21: group = ModalGroups.G6; return true;
            case 40: group = ModalGroups.G7; return true;
            case 43: case 49: group = ModalGroups.G8; return true;
            case 50: case 51: group = ModalGroups.G11; return true;
            case 54: case 55: case 56: case 57: case 58: case 59: group = ModalGroups.G12; return true;
            case 61: case 64: group = ModalGroups.G13; return true;
            case 68: case 69: group = ModalGroups.G16; return true;
            case 93: case 94: case 95: group = ModalGroups.G5; return true;
            case 96: case 97: group = ModalGroups.G14; return true;
            case 98: case 99: group = ModalGroups.G10; return true;
            default: group = ModalGroups.None; return false;
        }
    }

    /// <summary>
    /// Modal group of an M word. An M word Grbl does not know is reported as a user command —
    /// the operator's own M codes are meant to reach the controller.
    /// </summary>
    private static ModalGroups MModalGroupOf(int iv) => iv switch
    {
        0 or 1 or 2 or 30 => ModalGroups.M4,
        3 or 4 or 5 => ModalGroups.M7,
        6 or 61 => ModalGroups.M6,
        7 or 8 or 9 => ModalGroups.M8,
        48 or 49 or 50 or 51 or 52 or 53 or 56 => ModalGroups.M9,
        _ => ModalGroups.M10
    };

    // ── Value helpers ───────────────────────────────────────────

    /// <summary>
    /// Split a word value into its integer part and the tenths after the point, which is how a
    /// fractional command is written (G38.2 is 38 and 2).
    /// </summary>
    private static void SplitWordValue(double value, out int integerPart, out int fractionPart)
    {
        double floor = Math.Floor(value);
        integerPart = (int)floor;
        fractionPart = (int)Math.Round((value - floor) * 10.0, 0);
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

    /// <summary>Read a word's numeric value at the current position, or the reason it cannot be read.</summary>
    private bool TryReadParameter(out double value)
    {
        _error = null;

        var status = _exprEval.ReadParameter(_block, ref _pos, out value);

        if (status == OpStatus.OK)
            return true;

        _error = _exprEval.LastError ?? status.ToString();
        return false;
    }
}
