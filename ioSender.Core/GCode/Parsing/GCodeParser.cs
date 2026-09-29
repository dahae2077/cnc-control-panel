/*
 * GCodeParser.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Derived from CNC Core GCodeParser.cs — orchestrates the parsing pipeline:
 *   Tokenizer → Validator → Token builder + Modal state update.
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

using ioSender.Core.Expressions;
using ioSender.Core.GCode;
using ioSender.Core.GCode.Tokens;

namespace ioSender.Core.GCode.Parsing;

/// <summary>
/// Full GCode block parser — orchestrates tokenization, validation,
/// token building, and modal-state tracking.
///
/// Implements <see cref="IGCodeParser"/> so it can be injected into
/// job runners, preview generators, and communication layers.
/// </summary>
public class GCodeParser : IGCodeParser
{
    private readonly GCodeTokenizer _tokenizer;
    private readonly GCodeValidator _validator;
    private readonly GCodeModalState _modalState;
    private readonly List<GCodeToken> _tokens = new();

    /// <summary>Tokens produced by the most recent ParseBlock call.</summary>
    public IReadOnlyList<GCodeToken> Tokens => _tokens.AsReadOnly();

    /// <summary>Current modal state (exposed for inspection).</summary>
    public GCodeModalState ModalState => _modalState;

    /// <summary>
    /// Raised when a tool change (M6) is encountered.
    /// </summary>
    public event Func<int, bool>? ToolChanged;

    /// <summary>Number of tool changes encountered since last Reset.</summary>
    public int ToolChanges { get; private set; }

    /// <summary>True if the program-end command (M2/M30) has been parsed.</summary>
    public bool ProgramEnd { get; private set; }

    public GCodeParser(INGCExpressionEvaluator exprEval)
    {
        _tokenizer = new GCodeTokenizer(exprEval);
        _validator = new GCodeValidator();
        _modalState = new GCodeModalState();
    }

    /// <inheritdoc />
    public ParseResult ParseBlock(string line)
    {
        _tokens.Clear();

        if (string.IsNullOrEmpty(line))
            return new ParseResult { Success = true };

        // ── 1. Tokenize ──────────────────────────────────────
        var result = _tokenizer.Tokenize(line, _modalState);

        if (result.ErrorMessage != null)
            return new ParseResult { Success = false, ErrorMessage = result.ErrorMessage };

        if (result.IsComment)
        {
            if (result.CommentText != null)
                _tokens.Add(new GCComment(Commands.Comment, 0, result.CommentText, result.BlockDelete));
            return new ParseResult { Success = true, Tokens = Tokens, IsComment = true };
        }

        if (result.Flags == WordFlags.None && result.ModalGroups == ModalGroups.None)
            return new ParseResult { Success = true };

        // ── 2. Validate ──────────────────────────────────────
        var validation = _validator.Validate(result.Values, result.Flags, _modalState);
        if (!validation.IsValid)
            return new ParseResult { Success = false, ErrorMessage = validation.ErrorMessage };

        // ── 3. Build tokens from modal groups ────────────────
        var v = result.Values;
        var flags = result.Flags;
        var mg = result.ModalGroups;
        uint lineNum = flags.HasFlag(WordFlags.N) ? v.N : (uint)(_modalState.Line + 1);
        bool bd = result.BlockDelete;

        // Line number bookkeeping
        _modalState.Line = (int)(flags.HasFlag(WordFlags.N) ? v.N : (uint)(_modalState.Line + 1));

        // ── Comment ─────────────────────────────────────────
        if (result.CommentText != null)
            _tokens.Add(new GCComment(Commands.Comment, lineNum, result.CommentText, bd));

        // ── Feed rate mode (G93/G94/G95) ────────────────────
        if (mg.HasFlag(ModalGroups.G5))
        {
            // Feed rate mode token (G93/G94/G95)
            _tokens.Add(new GCodeToken(Commands.G94, lineNum, bd));
            _modalState.FeedRateMode = FeedRateMode.UnitsPerMin;
        }

        // ── Feed rate (F word) ──────────────────────────────
        if (flags.HasFlag(WordFlags.F))
        {
            double fr = _modalState.IsImperial ? v.F * 25.4d : v.F;
            _modalState.FeedRate = fr;
            _tokens.Add(new GCodeToken(Commands.Feedrate, lineNum, bd));
        }

        // ── Spindle RPM mode (G96/G97) ──────────────────────
        if (mg.HasFlag(ModalGroups.G14))
        {
            _tokens.Add(new GCodeToken(Commands.G97, lineNum, bd));
            _modalState.SpindleRpmMode = true;
        }

        // ── Spindle speed (S word) ──────────────────────────
        if (flags.HasFlag(WordFlags.S))
        {
            _tokens.Add(new GCodeToken(Commands.SpindleRPM, lineNum, bd));
        }

        // ── Tool select (T word) ────────────────────────────
        if (flags.HasFlag(WordFlags.T))
        {
            _modalState.Tool = v.T;
            _tokens.Add(new GCodeToken(Commands.ToolSelect, lineNum, bd));
            ToolChanged?.Invoke(v.T);
        }

        if (!mg.HasFlag(ModalGroups.G1) || mg != ModalGroups.G1)
        {
            // ── Tool change (M6) ────────────────────────────
            if (mg.HasFlag(ModalGroups.M6))
            {
                ToolChanges++;
                _tokens.Add(new GCodeToken(Commands.M6, lineNum, bd));
            }

            // ── Spindle control (M3/M4/M5) ──────────────────
            if (mg.HasFlag(ModalGroups.M7))
            {
                if (v.M == 3) _modalState.SpindleState = SpindleState.CW;
                else if (v.M == 4) _modalState.SpindleState = SpindleState.CCW;
                else _modalState.SpindleState = SpindleState.Off;
                _tokens.Add(new GCodeToken(
                    v.M == 3 ? Commands.M3 : (v.M == 4 ? Commands.M4 : Commands.M5),
                    lineNum, bd));
            }

            // ── Coolant (M7/M8/M9) ──────────────────────────
            if (mg.HasFlag(ModalGroups.M8))
            {
                if (v.M == 7) _modalState.CoolantState = CoolantState.Mist;
                else if (v.M == 8) _modalState.CoolantState = CoolantState.Flood;
                else _modalState.CoolantState = CoolantState.Off;
                _tokens.Add(new GCodeToken(
                    v.M == 7 ? Commands.M7 : (v.M == 8 ? Commands.M8 : Commands.M9),
                    lineNum, bd));
            }

            // ── Override control (M48-M56) ──────────────────
            if (mg.HasFlag(ModalGroups.M9))
            {
                _tokens.Add(new GCodeToken(Commands.M48, lineNum, bd));
            }

            // ── User M commands ─────────────────────────────
            if (mg.HasFlag(ModalGroups.M10))
            {
                _tokens.Add(new GCodeToken(Commands.UserMCommand, lineNum, bd));
            }

            // ── Dwell (G4) ──────────────────────────────────
            if (mg.HasFlag(ModalGroups.G0) && flags.HasFlag(WordFlags.G))
            {
                // G4 detected during tokenization — we know G is present
                // Need to determine which non-modal G command it is
                // For now, handle G4 dwell specifically
                if (flags.HasFlag(WordFlags.P))
                {
                    _tokens.Add(new GCodeToken(Commands.G4, lineNum, bd));
                }
            }

            // ── Plane (G17/G18/G19) ─────────────────────────
            if (mg.HasFlag(ModalGroups.G2))
            {
                _tokens.Add(new GCodeToken(Commands.G17, lineNum, bd));
            }

            // ── Lathe mode (G7/G8) ──────────────────────────
            if (mg.HasFlag(ModalGroups.G15))
            {
                _tokens.Add(new GCodeToken(Commands.G7, lineNum, bd));
            }

            // ── Units (G20/G21) ─────────────────────────────
            if (mg.HasFlag(ModalGroups.G6))
            {
                _tokens.Add(new GCodeToken(Commands.G21, lineNum, bd));
            }

            // ── Scaling (G50/G51) ───────────────────────────
            if (mg.HasFlag(ModalGroups.G11))
            {
                _tokens.Add(new GCodeToken(Commands.G51, lineNum, bd));
            }

            // ── Cutter radius compensation (G40) ────────────
            if (mg.HasFlag(ModalGroups.G7))
            {
                _tokens.Add(new GCodeToken(Commands.G40, lineNum, bd));
            }

            // ── Tool length offset (G43/G43.1/G49) ──────────
            if (mg.HasFlag(ModalGroups.G8))
            {
                _tokens.Add(new GCodeToken(Commands.G43, lineNum, bd));
            }

            // ── Coordinate system (G54-G59) ─────────────────
            if (mg.HasFlag(ModalGroups.G12))
            {
                _tokens.Add(new GCodeToken(Commands.G54, lineNum, bd));
            }

            // ── Path control (G61/G64) ──────────────────────
            if (mg.HasFlag(ModalGroups.G13))
            {
                _tokens.Add(new GCodeToken(Commands.G64, lineNum, bd));
            }

            // ── Distance mode (G90/G91) ─────────────────────
            if (mg.HasFlag(ModalGroups.G3))
            {
                _tokens.Add(new GCodeToken(Commands.G90, lineNum, bd));
            }

            // ── IJK mode (G90.1/G91.1) ──────────────────────
            if (mg.HasFlag(ModalGroups.G4))
            {
                _tokens.Add(new GCodeToken(Commands.G90_1, lineNum, bd));
            }

            // ── Return mode (G98/G99) ───────────────────────
            if (mg.HasFlag(ModalGroups.G10))
            {
                _tokens.Add(new GCodeToken(Commands.G98, lineNum, bd));
            }

            // ── Rotation (G68/G69) ──────────────────────────
            if (mg.HasFlag(ModalGroups.G16))
            {
                _tokens.Add(new GCodeToken(Commands.G68, lineNum, bd));
            }

            // ── Non-modal G commands ────────────────────────
            if (mg.HasFlag(ModalGroups.G0) && !mg.HasFlag(ModalGroups.G1))
            {
                // G10, G28, G30, G53, G92, G65 etc.
                // Simplified: add a generic token
                if (flags.HasFlag(WordFlags.G))
                {
                    _tokens.Add(new GCodeToken(Commands.G0, lineNum, bd));
                }
            }
        }

        // ── Cancel canned cycle (G80) ───────────────────────
        if (mg.HasFlag(ModalGroups.G1) && !flags.HasFlag(WordFlags.G))
        {
            // Explicit G80 detection would need more context
        }

        // ── Motion commands ─────────────────────────────────
        if (result.AxisWords != AxisFlags.None || result.IJKWords != IJKFlags.None ||
            mg.HasFlag(ModalGroups.G1))
        {
            Commands motionCmd = _modalState.MotionMode switch
            {
                MotionMode.G0 => Commands.G0,
                MotionMode.G1 => Commands.G1,
                MotionMode.G2 => Commands.G2,
                MotionMode.G3 => Commands.G3,
                MotionMode.G5 => Commands.G5,
                MotionMode.G5_1 => Commands.G5_1,
                MotionMode.G33 => Commands.G33,
                MotionMode.G38_2 => Commands.G38_2,
                MotionMode.G38_3 => Commands.G38_3,
                MotionMode.G38_4 => Commands.G38_4,
                MotionMode.G38_5 => Commands.G38_5,
                MotionMode.G73 => Commands.G73,
                MotionMode.G76 => Commands.G76,
                MotionMode.G81 => Commands.G81,
                MotionMode.G82 => Commands.G82,
                MotionMode.G83 => Commands.G83,
                MotionMode.G84 => Commands.G84,
                MotionMode.G85 => Commands.G85,
                MotionMode.G86 => Commands.G86,
                MotionMode.G89 => Commands.G89,
                _ => Commands.Undefined
            };

            if (motionCmd != Commands.Undefined)
            {
                _tokens.Add(new GCodeToken(motionCmd, lineNum, bd));
            }
        }

        // ── Program flow (M0/M1/M2/M30) ─────────────────────
        if (mg.HasFlag(ModalGroups.M4))
        {
            Commands flowCmd = v.M switch
            {
                0 => Commands.M0,
                1 => Commands.M1,
                2 => Commands.M2,
                30 => Commands.M30,
                _ => Commands.M0
            };
            ProgramEnd = flowCmd is Commands.M2 or Commands.M30;
            _tokens.Add(new GCodeToken(flowCmd, lineNum, bd));
        }

        // ── Update modal state ──────────────────────────────
        foreach (var token in _tokens)
        {
            if (token.Command != Commands.Undefined)
                _modalState.Update(token.Command);
        }

        return new ParseResult { Success = true, Tokens = Tokens };
    }

    /// <inheritdoc />
    public void Reset()
    {
        _modalState.Reset();
        _tokens.Clear();
        ToolChanges = 0;
        ProgramEnd = false;
    }
}
