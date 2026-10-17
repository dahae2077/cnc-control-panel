/*
 * GCodeParser.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Derived from CNC Core GCodeParser.cs — orchestrates the parsing pipeline:
 *   Tokenizer → Token builder + Modal state update.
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
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Parsing;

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
    private readonly GCodeModalState _modalState;
    private readonly INGCExpressionEvaluator _exprEval;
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
    private int ToolChanges { get; set; }

    /// <summary>True if the program-end command (M2/M30) has been parsed.</summary>
    public bool ProgramEnd { get; private set; }

    public GCodeParser(INGCExpressionEvaluator exprEval)
    {
        _exprEval = exprEval;
        _tokenizer = new GCodeTokenizer(exprEval);
        _modalState = new GCodeModalState();
    }

    /// <inheritdoc/>
    public bool TryEvaluateExpression(string expression, out double value)
    {
        value = 0d;

        if (string.IsNullOrWhiteSpace(expression))
            return false;

        int pos = 0;

        // The evaluator reads a value from a position in a line, and an O-word condition is written
        // the way a block writes one ([#1 LT 3]), so it is read the same way.
        return _exprEval.ReadParameter(expression, ref pos, out value) == OpStatus.OK;
    }

    /// <inheritdoc/>
    public double GetParameter(int number) => _exprEval.GetNumberedParameter(number);

    /// <inheritdoc/>
    public void SetParameter(int number, double value) =>
        _exprEval.SetNumberedParameter(number, value);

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

        // ── 2. Build tokens from modal groups ────────────────
        uint lineNum = result.Flags.HasFlag(WordFlags.N) ? result.Values.N : (uint)(_modalState.Line + 1);
        bool bd = result.BlockDelete;

        // Line number bookkeeping
        _modalState.Line = (int)(result.Flags.HasFlag(WordFlags.N) ? result.Values.N : (uint)(_modalState.Line + 1));

        // ── Comment ─────────────────────────────────────────
        if (result.CommentText != null)
            _tokens.Add(new GCComment(Commands.Comment, lineNum, result.CommentText, bd));

        AddFeedAndSpeedWords(result, lineNum, bd);
        AddNonMotionWords(result, lineNum, bd);
        AddMotionWord(result, lineNum, bd);
        AddProgramFlowWord(result, lineNum, bd);

        if (ValidateRequiredWords(result) is { } error)
            return new ParseResult { Success = false, ErrorMessage = error };

        UpdateModalState();

        return new ParseResult { Success = true, Tokens = Tokens };
    }

    /// <summary>
    /// Semantic validation of the tokens built for this block — the message naming the words a
    /// command is missing, or <c>null</c> when the block is complete.
    ///
    /// The tokenizer catches modal-group conflicts and repeated words; what a command needs on
    /// its own line (a dwell's P, an arc's R or I/J/K, a threading block's P/I/J/K) was never
    /// checked. Only blocks that write a G word are checked: a block that merely continues the
    /// active motion mode carries no command of its own to require words for.
    /// </summary>
    private string? ValidateRequiredWords(TokenizeResult result)
    {
        if (!result.Flags.HasFlag(WordFlags.G))
            return null;

        foreach (var token in _tokens)
        {
            if (!RequiredWordsValidator.ValidateRequiredWords(token.Command, result.Flags, out string? missing))
                return missing;
        }

        return null;
    }

    /// <summary>Fold the commands of this block into the modal state.</summary>
    private void UpdateModalState()
    {
        foreach (var token in _tokens)
        {
            if (token.Command != Commands.Undefined)
                _modalState.Update(token.Command);
        }
    }

    // ── Feed rate, spindle speed and tool select ────────────

    /// <summary>
    /// Add the tokens for the feed rate mode (G93/G94/G95), the feed rate (F word),
    /// the spindle RPM mode (G96/G97), the spindle speed (S word) and tool select (T word).
    /// </summary>
    private void AddFeedAndSpeedWords(TokenizeResult result, uint lineNum, bool bd)
    {
        var v = result.Values;
        var flags = result.Flags;
        var mg = result.ModalGroups;

        // ── Feed rate mode (G93/G94/G95) ────────────────────
        if (mg.HasFlag(ModalGroups.G5))
        {
            // Feed rate mode token (G93/G94/G95)
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G5, Commands.G94), lineNum, bd));
            _modalState.FeedRateMode = FeedRateMode.UnitsPerMin;
        }

        // ── Feed rate (F word) ──────────────────────────────
        if (flags.HasFlag(WordFlags.F))
        {
            double fr = _modalState.IsImperial ? v.F * 25.4d : v.F;
            _modalState.FeedRate = fr;

            // Typed token: consumers (the toolpath emulator) read the value from
            // GCFeedrate, so emitting a bare GCodeToken silently dropped the feed rate.
            _tokens.Add(new GCFeedrate(Commands.Feedrate, lineNum, fr, bd));
        }

        // ── Spindle RPM mode (G96/G97) ──────────────────────
        if (mg.HasFlag(ModalGroups.G14))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G14, Commands.G97), lineNum, bd));
            _modalState.SpindleRpmMode = true;
        }

        // ── Spindle speed (S word) ──────────────────────────
        if (flags.HasFlag(WordFlags.S))
        {
            // Spindle index (S…$n) is not parsed yet; -1 means "not specified" and keeps
            // GCSpindleRPM.ToString free of a bogus $0 suffix.
            _tokens.Add(new GCSpindleRPM(Commands.SpindleRPM, lineNum, v.S, -1, bd));
        }

        // ── Tool select (T word) ────────────────────────────
        if (flags.HasFlag(WordFlags.T))
        {
            _modalState.Tool = v.T;
            _tokens.Add(new GCodeToken(Commands.ToolSelect, lineNum, bd));
            ToolChanged?.Invoke(v.T);
        }
    }

    // ── Words outside the motion group ──────────────────────

    /// <summary>
    /// Add the tokens for every word of a block that programs something other than motion,
    /// in the order they are reported: M words, then the non-modal G word, then the modal
    /// G groups.
    /// </summary>
    private void AddNonMotionWords(TokenizeResult result, uint lineNum, bool bd)
    {
        // A block whose only modal group is motion programs a move and nothing else.
        if (result.ModalGroups == ModalGroups.G1)
            return;

        AddMCommandWords(result, lineNum, bd);
        AddNonModalGWord(result, lineNum, bd);
        AddMachineModeGWords(result, lineNum, bd);
        AddOffsetGWords(result, lineNum, bd);
        AddModalGWords(result, lineNum, bd);
    }

    /// <summary>M6 tool change, M3/M4/M5 spindle, M7/M8/M9 coolant, M48-M56 override, user M commands.</summary>
    private void AddMCommandWords(TokenizeResult result, uint lineNum, bool bd)
    {
        var mg = result.ModalGroups;

        // ── Tool change (M6) ────────────────────────────────
        if (mg.HasFlag(ModalGroups.M6))
        {
            ToolChanges++;
            _tokens.Add(new GCodeToken(Commands.M6, lineNum, bd));
        }

        // ── Spindle control (M3/M4/M5) ──────────────────────
        if (mg.HasFlag(ModalGroups.M7))
        {
            // Read the command of the word in this group: a block may carry several M words
            // (M3 M8), and the single M value holds only the last of them.
            Commands spindle = WordOf(result, ModalGroups.M7, Commands.M5);

            if (spindle == Commands.M3) _modalState.SpindleState = SpindleState.CW;
            else if (spindle == Commands.M4) _modalState.SpindleState = SpindleState.CCW;
            else _modalState.SpindleState = SpindleState.Off;

            _tokens.Add(new GCodeToken(spindle, lineNum, bd));
        }

        // ── Coolant (M7/M8/M9) ──────────────────────────────
        if (mg.HasFlag(ModalGroups.M8))
        {
            Commands coolant = WordOf(result, ModalGroups.M8, Commands.M9);

            if (coolant == Commands.M7) _modalState.CoolantState = CoolantState.Mist;
            else if (coolant == Commands.M8) _modalState.CoolantState = CoolantState.Flood;
            else _modalState.CoolantState = CoolantState.Off;

            _tokens.Add(new GCodeToken(coolant, lineNum, bd));
        }

        // ── Override control (M48-M56) ──────────────────────
        if (mg.HasFlag(ModalGroups.M9))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.M9, Commands.M48), lineNum, bd));
        }

        // ── User M commands ─────────────────────────────────
        if (mg.HasFlag(ModalGroups.M10))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.M10, Commands.UserMCommand), lineNum, bd));
        }
    }

    /// <summary>
    /// Non-modal G commands (G4, G10, G28, G30, G53, G92, G92.1) — these program one command
    /// and nothing more, so their axis words belong to them and not to a move.
    /// </summary>
    private void AddNonModalGWord(TokenizeResult result, uint lineNum, bool bd)
    {
        if (!result.ModalGroups.HasFlag(ModalGroups.G0))
            return;

        // This used to emit a fixed G0 token, which both lost the command and told the
        // modal state that the motion mode had become G0 — a G92 block after G1 turned
        // every following axis-only block into a rapid.
        Commands nonModal = WordOf(result, ModalGroups.G0, Commands.Undefined);

        if (nonModal != Commands.Undefined)
        {
            // G92 says which axes it offsets, so it needs the typed token the emulator
            // reads the axis words from.
            _tokens.Add(nonModal == Commands.G92
                ? new GCAxisCommand9(nonModal, lineNum, result.Values.XYZ, result.AxisWords, bd)
                : new GCodeToken(nonModal, lineNum, bd));
        }
    }

    /// <summary>Plane (G17/G18/G19), lathe mode (G7/G8) and units (G20/G21).</summary>
    private void AddMachineModeGWords(TokenizeResult result, uint lineNum, bool bd)
    {
        var mg = result.ModalGroups;

        // ── Plane (G17/G18/G19) ─────────────────────────────
        if (mg.HasFlag(ModalGroups.G2))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G2, Commands.G17), lineNum, bd));
        }

        // ── Lathe mode (G7/G8) ──────────────────────────────
        if (mg.HasFlag(ModalGroups.G15))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G15, Commands.G7), lineNum, bd));
        }

        // ── Units (G20/G21) ────────────────────────────────
        if (mg.HasFlag(ModalGroups.G6))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G6, Commands.G21), lineNum, bd));
        }
    }

    /// <summary>
    /// Scaling (G50/G51), cutter radius compensation (G40) and tool length offset
    /// (G43/G43.1/G49) — the G words whose factors are read off typed tokens.
    /// </summary>
    private void AddOffsetGWords(TokenizeResult result, uint lineNum, bool bd)
    {
        var mg = result.ModalGroups;
        var v = result.Values;

        // ── Scaling (G50/G51) ───────────────────────────────
        if (mg.HasFlag(ModalGroups.G11))
        {
            Commands scaling = WordOf(result, ModalGroups.G11, Commands.G51);

            // G51 takes its factors from axis words, which the emulator reads off the
            // typed token; a plain token dropped them and scaling did nothing.
            _tokens.Add(scaling == Commands.G51
                ? new GCScaling(scaling, lineNum, v.XYZ, result.AxisWords, bd)
                : new GCodeToken(scaling, lineNum, bd));
        }

        // ── Cutter radius compensation (G40) ────────────────
        if (mg.HasFlag(ModalGroups.G7))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G7, Commands.G40), lineNum, bd));
        }

        // ── Tool length offset (G43/G43.1/G49) ──────────────
        if (mg.HasFlag(ModalGroups.G8))
        {
            Commands toolOffset = WordOf(result, ModalGroups.G8, Commands.G43);

            // G43 takes its offset from the table by the tool its H word names, while
            // G43.1/G43.2 carry the offset itself in axis words. A plain token dropped both,
            // so the emulator had nothing to apply either form with; G49 only cancels.
            _tokens.Add(toolOffset == Commands.G49
                ? new GCodeToken(toolOffset, lineNum, bd)
                : new GCToolOffsets(toolOffset, lineNum, v.XYZ, result.AxisWords, bd) { H = (int)v.H });
        }
    }

    /// <summary>
    /// The remaining modal G groups: work coordinate system (G54-G59), path control
    /// (G61/G64), distance mode (G90/G91), IJK mode (G90.1/G91.1), canned-cycle return mode
    /// (G98/G99) and rotation (G68/G69).
    ///
    /// G80 (cancel canned cycle) is not detected explicitly — telling it apart from the other
    /// words of its group would need more context than a block carries.
    /// </summary>
    private void AddModalGWords(TokenizeResult result, uint lineNum, bool bd)
    {
        var mg = result.ModalGroups;
        var v = result.Values;

        // ── Coordinate system (G54-G59) ─────────────────────
        if (mg.HasFlag(ModalGroups.G12))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G12, Commands.G54), lineNum, bd));
        }

        // ── Path control (G61/G64) ──────────────────────────
        if (mg.HasFlag(ModalGroups.G13))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G13, Commands.G64), lineNum, bd));
        }

        // ── Distance mode (G90/G91) ─────────────────────────
        if (mg.HasFlag(ModalGroups.G3))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G3, Commands.G90), lineNum, bd));
        }

        // ── IJK mode (G90.1/G91.1) ──────────────────────────
        if (mg.HasFlag(ModalGroups.G4))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G4, Commands.G90_1), lineNum, bd));
        }

        // ── Return mode (G98/G99) ───────────────────────────
        if (mg.HasFlag(ModalGroups.G10))
        {
            _tokens.Add(new GCodeToken(WordOf(result, ModalGroups.G10, Commands.G98), lineNum, bd));
        }

        // ── Rotation (G68/G69) ──────────────────────────────
        if (mg.HasFlag(ModalGroups.G16))
        {
            Commands rotation = WordOf(result, ModalGroups.G16, Commands.G68);

            // G68 takes its angle from the R word; a plain token dropped it, so the
            // rotation never reached the emulator.
            _tokens.Add(rotation == Commands.G68
                ? new GCRotate(rotation, lineNum, v.XYZ, result.AxisWords, v.R, bd)
                : new GCodeToken(rotation, lineNum, bd));
        }
    }

    // ── Motion and program flow ─────────────────────────────

    /// <summary>
    /// A motion G word in this block wins (G0/G1/G2/...). A block without any G word
    /// continues the active motion mode when it carries axis or IJK words.
    ///
    /// A block whose G word is not a motion command (G92, G53, G10, ...) programs that
    /// command and nothing more: its axis words belong to it, not to a move. Treating them
    /// as motion used to draw a move towards the origin wherever a program changed G92.
    /// </summary>
    private void AddMotionWord(TokenizeResult result, uint lineNum, bool bd)
    {
        Commands explicitMotion = WordOf(result, ModalGroups.G1, Commands.Undefined);

        if (explicitMotion != Commands.Undefined)
        {
            _tokens.Add(CreateMotionToken(explicitMotion, lineNum, result, result.Values, bd));
            return;
        }

        if (result.Flags.HasFlag(WordFlags.G)
            || (result.AxisWords == AxisFlags.None && result.IJKWords == IJKFlags.None))
            return;

        Commands motionCmd = ActiveMotionCommand();

        if (motionCmd != Commands.Undefined)
            _tokens.Add(CreateMotionToken(motionCmd, lineNum, result, result.Values, bd));
    }

    /// <summary>Command the modal motion mode stands for, or <see cref="Commands.Undefined"/>.</summary>
    private Commands ActiveMotionCommand() => _modalState.MotionMode switch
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

    /// <summary>Program flow (M0/M1/M2/M30).</summary>
    private void AddProgramFlowWord(TokenizeResult result, uint lineNum, bool bd)
    {
        if (!result.ModalGroups.HasFlag(ModalGroups.M4))
            return;

        // As with spindle and coolant, the block's last M word is not necessarily this one:
        // `M30 M9` used to report no program end because v.M held the M9.
        Commands flowCmd = WordOf(result, ModalGroups.M4, Commands.M0);
        ProgramEnd = flowCmd is Commands.M2 or Commands.M30;
        _tokens.Add(new GCodeToken(flowCmd, lineNum, bd));
    }

    /// <summary>
    /// Build the concrete token for a motion command. The toolpath emulator casts
    /// the token to <c>GCAxisCommand9</c> / <see cref="GCArc"/> /
    /// <see cref="GCCannedDrill"/>, so emitting a plain <see cref="GCodeToken"/>
    /// would make it skip the move entirely.
    /// </summary>
    private GCodeToken CreateMotionToken(Commands command, uint lineNum,
                                         TokenizeResult result, GCValues v, bool bd)
    {
        switch (command)
        {
            case Commands.G0:
            case Commands.G1:
            case Commands.G38_2:
            case Commands.G38_3:
                return new GCLinearMotion(command, lineNum, v.XYZ, result.AxisWords, bd);

            case Commands.G2:
            case Commands.G3:
                return new GCArc(command, lineNum, v.XYZ, result.AxisWords,
                                 v.IJK, result.IJKWords, v.R, (int)v.P, _modalState.IJKMode, bd);

            case Commands.G73:
            case Commands.G81:
            case Commands.G82:
            case Commands.G83:
            case Commands.G85:
            case Commands.G86:
            case Commands.G89:
                return new GCCannedDrill(command, lineNum, v.XYZ, result.AxisWords,
                                         v.R, (uint)v.L, v.P, v.Q, bd);

            default:
                return new GCodeToken(command, lineNum, bd);
        }
    }

    /// <summary>
    /// Command of the word that the tokenizer classified into
    /// <paramref name="group"/>, or <paramref name="fallback"/> when the block has no
    /// such word. Without this the parser would emit a fixed representative command
    /// per modal group and the real value (G91, G20, G55, G1, ...) would be lost.
    /// </summary>
    private static Commands WordOf(TokenizeResult result, ModalGroups group, Commands fallback)
    {
        foreach (var (wordGroup, command) in result.Words)
        {
            if (wordGroup == group && command != Commands.Undefined)
                return command;
        }
        return fallback;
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
