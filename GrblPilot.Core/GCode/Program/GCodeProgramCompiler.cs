/*
 * GCodeProgramCompiler.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.Generic;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Program;

/// <summary>
/// Default <see cref="IGCodeProgramCompiler"/>: scan the flow, then walk the program the way the
/// controller will, parsing each block as the run reaches it.
/// </summary>
/// <remarks>
/// <para>
/// The parser is taken from <paramref name="parserFactory"/> once per compile and is the only one the
/// walk uses. That is what makes the expansion the controller's: the modal state (units, distance
/// mode, plane, coordinate system, tool length) follows the order the blocks are reached, and so do
/// the program's parameters — <c>#1 = [#1 + 1]</c> in a loop counts up because the assignment is read
/// again on every pass.
/// </para>
/// <para>
/// The work a call does is attributed to the line that called it: that is the line a sender has sent
/// and counted, so a listing's "this line is running" and the time charged to it agree.
/// </para>
/// </remarks>
public sealed class GCodeProgramCompiler : IGCodeProgramCompiler
{
    private readonly Func<IGCodeParser> _parserFactory;
    private readonly GCodeFlowLimits _limits;

    public GCodeProgramCompiler(Func<IGCodeParser> parserFactory, GCodeFlowLimits? limits = null)
    {
        _parserFactory = parserFactory ?? throw new ArgumentNullException(nameof(parserFactory));
        _limits = limits ?? GCodeFlowLimits.Default;
    }

    /// <inheritdoc/>
    public GCodeProgram Compile(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (lines.Count == 0)
            return GCodeProgram.Empty;

        var walk = new Walk(GCodeFlowScanner.Scan(lines), _parserFactory(), lines, _limits);
        walk.Run();

        return new GCodeProgram(walk.Tokens, walk.SourceLineOf, walk.Issues);
    }

    /// <summary>
    /// One compile in progress: the program, the parser reading it, and where the walk has got to.
    /// </summary>
    /// <remarks>
    /// A walk is an object of its own rather than fields of the compiler: compiling is what a viewer
    /// does on a background thread, at the same time as a time estimate is being made, and a compiler
    /// that kept the walk in its own fields would mix the two.
    /// </remarks>
    private sealed class Walk
    {
        private readonly GCodeFlowMap _map;
        private readonly IGCodeParser _parser;
        private readonly IReadOnlyList<string> _lines;
        private readonly GCodeFlowLimits _limits;
        private readonly Stack<FlowFrame> _frames = new();

        private int _line;
        private int _callSite = -1;   // line of the outermost call the walk is inside
        private bool _done;

        public Walk(GCodeFlowMap map, IGCodeParser parser, IReadOnlyList<string> lines, GCodeFlowLimits limits)
        {
            _map = map;
            _parser = parser;
            _lines = lines;
            _limits = limits;

            Issues.AddRange(map.Issues);
        }

        /// <summary>The blocks to run, in execution order.</summary>
        public List<GCodeToken> Tokens { get; } = new();

        /// <summary>Which source line each block's line number came from.</summary>
        internal Dictionary<uint, int> SourceLineOf { get; } = new();

        /// <summary>What could not be expanded.</summary>
        public List<GCodeFlowIssue> Issues { get; } = new();

        /// <summary>The line a block belongs to: a call site while a call is running.</summary>
        private int SourceLine => _callSite >= 0 ? _callSite : _line;

        public void Run()
        {
            while (!_done && _line >= 0 && _line < _lines.Count)
            {
                GCodeFlowMarker marker = _map.Markers[_line];

                switch (marker.Kind)
                {
                    case GCodeFlowKind.Ordinary:
                    case GCodeFlowKind.Unsupported:
                        ReadBlock();
                        break;

                    case GCodeFlowKind.Label:
                        _line++;          // a label names what follows; it runs nothing
                        break;

                    case GCodeFlowKind.Sub:
                        // A definition runs when it is called, not where it is written.
                        _line = _map.EndOf(_line) is int end ? end + 1 : _line + 1;
                        break;

                    case GCodeFlowKind.EndSub:
                    case GCodeFlowKind.Return:
                        LeaveSubroutine();
                        break;

                    case GCodeFlowKind.While:
                        EnterWhile();
                        break;

                    case GCodeFlowKind.EndWhile:
                        CloseWhile();
                        break;

                    case GCodeFlowKind.Repeat:
                        EnterRepeat();
                        break;

                    case GCodeFlowKind.EndRepeat:
                        CloseRepeat();
                        break;

                    case GCodeFlowKind.If:
                        EnterIf();
                        break;

                    case GCodeFlowKind.ElseIf:
                        ContinueIf();
                        break;

                    case GCodeFlowKind.Else:
                        TakeElse();
                        break;

                    case GCodeFlowKind.EndIf:
                        CloseIf();
                        break;

                    case GCodeFlowKind.Call:
                        EnterCall(marker);
                        break;

                    default:
                        _line++;
                        break;
                }
            }
        }

        /// <summary>Parse the block on the current line and keep the tokens it produced.</summary>
        private void ReadBlock()
        {
            foreach (GCodeToken token in _parser.ParseBlock(_lines[_line]).Tokens)
            {
                Tokens.Add(token);
                SourceLineOf[token.LineNumber] = SourceLine;
            }

            // M2/M30 stops the run. It matters here because a subroutine may be written after the
            // program end — which is where an M98-style program puts it — and those lines are reached
            // by a call, not by falling through.
            if (_parser.ProgramEnd && _frames.Count == 0)
                _done = true;

            if (Tokens.Count > _limits.MaxBlocks)
            {
                Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.TooManyBlocks, _line));
                _done = true;
            }

            _line++;
        }

        /// <summary>Leave a subroutine's body: another pass if the call asked for one, else the call site.</summary>
        private void LeaveSubroutine()
        {
            if (_frames.Count > 0 && _frames.Peek().Kind == GCodeFlowKind.Call && _frames.Peek().End == _line)
            {
                FlowFrame call = _frames.Pop();

                if (call.Remaining > 0)
                {
                    call.Remaining--;
                    _frames.Push(call);
                    _line = call.BodyStart;
                    return;
                }

                if (_frames.Count == 0)
                    _callSite = -1;

                RestoreLocals(call.Saved);
                _line = call.CallSite;
                return;
            }

            // Not the end of a call this walk is inside: a stray M99 is the controller's business, so
            // the block reads like any other.
            ReadBlock();
        }

        private void EnterWhile()
        {
            if (_map.EndOf(_line) is not int end)
            {
                Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnmatchedControlWord, _line));
                _line++;
                return;
            }

            if (!TryEvaluate(_map.Markers[_line].Expression, out double condition) || condition == 0d)
            {
                _line = end + 1;      // the condition is false, or cannot be read: the body is skipped
                return;
            }

            if (!Push(new FlowFrame { Kind = GCodeFlowKind.While, Line = _line, End = end }))
                return;

            _line++;
        }

        private void CloseWhile()
        {
            if (!IsIn(GCodeFlowKind.While))
                return;

            // Back to the condition: the while line reads it again and decides whether to go on.
            _line = _frames.Pop().Line;
        }

        private void EnterRepeat()
        {
            if (_map.EndOf(_line) is not int end)
            {
                Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnmatchedControlWord, _line));
                _line++;
                return;
            }

            // A repeat with no count runs once: LinuxCNC asks for [n], and anything else would be a
            // guess at what the operator meant.
            if (!TryEvaluate(_map.Markers[_line].Expression ?? "1", out double count) || count <= 0d)
            {
                _line = end + 1;
                return;
            }

            if (!Push(new FlowFrame
                {
                    Kind = GCodeFlowKind.Repeat,
                    Line = _line,
                    End = end,
                    Remaining = (int)count - 1
                }))
            {
                return;
            }

            _line++;
        }

        private void CloseRepeat()
        {
            if (!IsIn(GCodeFlowKind.Repeat))
                return;

            FlowFrame loop = _frames.Peek();

            if (loop.Remaining > 0)
            {
                loop.Remaining--;
                _line = loop.Line + 1;   // the body again, without re-reading the count
                return;
            }

            _frames.Pop();
            _line++;
        }

        private void EnterIf()
        {
            if (_map.EndOf(_line) is not int end)
            {
                Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnmatchedControlWord, _line));
                _line++;
                return;
            }

            if (!TryEvaluate(_map.Markers[_line].Expression, out double value))
            {
                _line = end + 1;     // nothing to decide with, so no branch runs
                return;
            }

            bool taken = value != 0d;

            if (!Push(new FlowFrame { Kind = GCodeFlowKind.If, End = end, Taken = taken }))
                return;

            _line = taken ? _line + 1 : _map.FollowsOf(_line, end);
        }

        private void ContinueIf()
        {
            if (!IsIn(GCodeFlowKind.If))
                return;

            FlowFrame branch = _frames.Peek();

            if (branch.Taken)
            {
                _line = branch.End + 1;   // a branch of this conditional has already run
                return;
            }

            if (!TryEvaluate(_map.Markers[_line].Expression, out double value))
            {
                _line = branch.End + 1;
                return;
            }

            if (value != 0d)
            {
                branch.Taken = true;
                _line++;
                return;
            }

            _line = _map.FollowsOf(_line, branch.End);
        }

        private void TakeElse()
        {
            if (!IsIn(GCodeFlowKind.If))
                return;

            FlowFrame branch = _frames.Peek();

            if (branch.Taken)
            {
                _line = branch.End + 1;
                return;
            }

            branch.Taken = true;
            _line++;
        }

        private void CloseIf()
        {
            if (!IsIn(GCodeFlowKind.If))
                return;

            _frames.Pop();
            _line++;
        }

        private void EnterCall(GCodeFlowMarker marker)
        {
            int call = _line;

            // A call block is read as well as followed: it may carry other words (a modal G90, say),
            // and those are part of the run. The call itself produces no motion.
            ReadBlock();

            if (_done)
                return;

            if (!_map.Subroutine(marker.Label, out int bodyStart, out int bodyEnd))
            {
                Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnknownSubroutine, call));
                return;
            }

            double[]? saved = AssignArguments(marker, call);

            if (!Push(new FlowFrame
                {
                    Kind = GCodeFlowKind.Call,
                    Line = call,
                    End = bodyEnd,
                    BodyStart = bodyStart,
                    CallSite = call + 1,
                    Remaining = Math.Max(1, marker.Repeats) - 1,
                    Saved = saved
                }))
            {
                RestoreLocals(saved);
                return;
            }

            if (_callSite < 0)
                _callSite = call;

            _line = bodyStart;
        }

        /// <summary>
        /// FANUC's local parameters — <c>#1</c> to <c>#33</c>: the ones a macro call passes its
        /// arguments in, and the ones its return hands back.
        /// </summary>
        private const int LocalParameterCount = 33;

        /// <summary>
        /// Give the macro the arguments its call passed, keeping what the locals held first.
        /// </summary>
        /// <param name="marker">The call, with its argument words as the block wrote them.</param>
        /// <param name="line">Line of the call, for an argument that does not read.</param>
        /// <returns>The local parameters as they were, or null when the call passes no arguments.</returns>
        /// <remarks>
        /// Each letter stands for one of the local parameters (A is #1 … Z is #26, FANUC's table), and
        /// the values are handed back when the call returns: a macro that calls another one must not
        /// lose its own arguments. A call without arguments leaves the locals alone — M98 and
        /// <c>O100 call</c> pass none, and FANUC's M98 does not save them either.
        /// </remarks>
        private double[]? AssignArguments(GCodeFlowMarker marker, int line)
        {
            if (marker.Arguments is not { Count: > 0 } arguments)
                return null;

            double[] saved = SaveLocals();

            foreach ((char letter, string text) in arguments)
            {
                int parameter = ParameterOf(letter);

                if (parameter == 0)
                    continue;

                if (_parser.TryEvaluateExpression(text, out double value))
                    _parser.SetParameter(parameter, value);
                else
                    Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.BadExpression, line));
            }

            return saved;
        }

        /// <summary>The local parameters as they stand.</summary>
        private double[] SaveLocals()
        {
            var saved = new double[LocalParameterCount];

            for (int i = 0; i < LocalParameterCount; i++)
                saved[i] = _parser.GetParameter(i + 1);

            return saved;
        }

        /// <summary>Hand the local parameters back the way they were before a call.</summary>
        private void RestoreLocals(double[]? saved)
        {
            if (saved is null)
                return;

            for (int i = 0; i < LocalParameterCount; i++)
                _parser.SetParameter(i + 1, saved[i]);
        }

        /// <summary>
        /// The local parameter a macro argument letter stands for, or 0 for a letter that is not one.
        /// </summary>
        /// <remarks>
        /// FANUC's table, which is what a macro program is written against: A #1, B #2, C #3, I #4,
        /// J #5, K #6, D #7, E #8, F #9, H #11, M #13, Q #17, R #18, S #19, T #20, U #21, V #22,
        /// W #23, X #24, Y #25, Z #26. G, L, N, O and P name the call rather than an argument.
        /// </remarks>
        private static int ParameterOf(char letter) => letter switch
        {
            'A' => 1,
            'B' => 2,
            'C' => 3,
            'I' => 4,
            'J' => 5,
            'K' => 6,
            'D' => 7,
            'E' => 8,
            'F' => 9,
            'H' => 11,
            'M' => 13,
            'Q' => 17,
            'R' => 18,
            'S' => 19,
            'T' => 20,
            'U' => 21,
            'V' => 22,
            'W' => 23,
            'X' => 24,
            'Y' => 25,
            'Z' => 26,
            _ => 0
        };

        /// <summary>
        /// True when the innermost construct is the one a closing word expects; a closing word that
        /// is not is reported and left to the parser rather than closing something else.
        /// </summary>
        private bool IsIn(GCodeFlowKind kind)
        {
            if (_frames.Count > 0 && _frames.Peek().Kind == kind)
                return true;

            Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.UnmatchedControlWord, _line));
            _line++;
            return false;
        }

        /// <summary>Enter a construct, or report that the program nests deeper than the limit allows.</summary>
        private bool Push(FlowFrame frame)
        {
            if (_frames.Count >= _limits.MaxDepth)
            {
                // The construct's own line: a call has already moved the walk on to its body.
                Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.TooDeep,
                    frame.Line >= 0 ? frame.Line : _line));

                _done = true;
                return false;
            }

            _frames.Push(frame);
            return true;
        }

        /// <summary>Evaluate a condition or count the program wrote, reporting one that does not read.</summary>
        private bool TryEvaluate(string? expression, out double value)
        {
            value = 0d;

            if (!string.IsNullOrWhiteSpace(expression) && _parser.TryEvaluateExpression(expression, out value))
                return true;

            Issues.Add(new GCodeFlowIssue(GCodeFlowProblem.BadExpression, _line));
            return false;
        }

        /// <summary>One construct the walk is inside: a loop, a conditional, or a call.</summary>
        private sealed class FlowFrame
        {
            public GCodeFlowKind Kind { get; init; }

            /// <summary>Line of the construct — where a loop goes back to, or where a call stands.</summary>
            public int Line { get; init; } = -1;

            /// <summary>Line that closes the construct.</summary>
            public int End { get; init; } = -1;

            /// <summary>First line of a call's body.</summary>
            public int BodyStart { get; init; }

            /// <summary>Where the walk resumes when a call returns.</summary>
            public int CallSite { get; init; }

            /// <summary>The local parameters as they were before a call, for its return to hand back.</summary>
            public double[]? Saved { get; init; }

            /// <summary>Iterations still to run (a call's L word, or a repeat).</summary>
            public int Remaining { get; set; }

            /// <summary>Whether a branch of this conditional has already run.</summary>
            public bool Taken { get; set; }
        }
    }
}
