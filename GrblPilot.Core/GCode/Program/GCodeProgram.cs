/*
 * GCodeProgram.cs - part of ioSender Core library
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
using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Program;

/// <summary>Something the flow scanner could not expand, and the line it is on.</summary>
public enum GCodeFlowProblem
{
    /// <summary>A call names a subroutine the program does not define.</summary>
    UnknownSubroutine,

    /// <summary>A control word has no partner: an end without its opener, or an opener never closed.</summary>
    UnmatchedControlWord,

    /// <summary>A flow word this build does not expand (DO/END, GOTO, BREAK, CONTINUE, ALARM, ERROR).</summary>
    UnsupportedKeyword,

    /// <summary>An expansion past the block limit — a loop that never ends, most likely.</summary>
    TooManyBlocks,

    /// <summary>Nesting past the depth limit.</summary>
    TooDeep,

    /// <summary>A condition or repeat count that does not evaluate to a number.</summary>
    BadExpression,
}

/// <summary>
/// One thing that went wrong while expanding a program: the problem, and the source line it is on.
/// </summary>
/// <remarks>
/// A program is expanded for what it will do, so a construct that is not expanded would quietly
/// under-report: a subroutine's time and path would be missing, or a loop would be counted once. The
/// issues are how that stays visible instead of silent.
/// </remarks>
/// <param name="Problem">What went wrong.</param>
/// <param name="SourceLine">Line of the source program it happens on (0-based).</param>
public readonly record struct GCodeFlowIssue(GCodeFlowProblem Problem, int SourceLine);

/// <summary>
/// A program's blocks, in the order the controller will run them: subroutines expanded where they are
/// called, loops unrolled, conditionals resolved — and each block still knowing which line of the
/// source program it came from.
/// </summary>
/// <remarks>
/// This is what a viewer draws and what a time estimate is built from. The sender never uses it: it
/// sends the lines as they are written and the controller runs the flow itself.
/// </remarks>
public sealed class GCodeProgram
{
    /// <summary>A program with no blocks.</summary>
    public static GCodeProgram Empty { get; } = new([], new Dictionary<uint, int>(), []);

    private readonly Dictionary<uint, int> _sourceLineOf;

    internal GCodeProgram(IReadOnlyList<GCodeToken> tokens, Dictionary<uint, int> sourceLineOf,
                          IReadOnlyList<GCodeFlowIssue> issues)
    {
        Tokens = tokens;
        Issues = issues;
        _sourceLineOf = sourceLineOf;
    }

    /// <summary>The blocks to run, in execution order.</summary>
    public IReadOnlyList<GCodeToken> Tokens { get; }

    /// <summary>What could not be expanded; empty for a program the scanner reads completely.</summary>
    public IReadOnlyList<GCodeFlowIssue> Issues { get; }

    /// <summary>True when every construct in the program was expanded.</summary>
    public bool IsComplete => Issues.Count == 0;

    /// <summary>
    /// Which line of the source program a block came from.
    /// </summary>
    /// <param name="lineNumber">The block's line number, as its tokens carry it.</param>
    /// <param name="sourceLine">Zero-based line of the program that was compiled.</param>
    /// <remarks>
    /// The work a subroutine or a macro does is attributed to the line that called it: that is the
    /// line a sender counts, so a listing's "this line is running" and the time charged to it agree.
    /// </remarks>
    public bool TryGetSourceLine(uint lineNumber, out int sourceLine) =>
        _sourceLineOf.TryGetValue(lineNumber, out sourceLine);
}
