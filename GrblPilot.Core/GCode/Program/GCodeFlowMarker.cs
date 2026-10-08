/*
 * GCodeFlowMarker.cs - part of ioSender Core library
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

namespace GrblPilot.Core.GCode.Program;

/// <summary>What a source line does to the order a program runs in.</summary>
internal enum GCodeFlowKind
{
    /// <summary>A block the controller runs where it stands.</summary>
    Ordinary,

    /// <summary><c>O100</c> on its own: a label, and nothing to run.</summary>
    Label,

    /// <summary><c>O100 sub</c> — a subroutine definition, skipped where it is written.</summary>
    Sub,

    /// <summary><c>O100 endsub</c> — the end of a definition.</summary>
    EndSub,

    /// <summary><c>O100 while [condition]</c>.</summary>
    While,

    /// <summary><c>O100 endwhile</c>.</summary>
    EndWhile,

    /// <summary><c>O100 if [condition]</c>.</summary>
    If,

    /// <summary><c>O100 elseif [condition]</c>.</summary>
    ElseIf,

    /// <summary><c>O100 else</c>.</summary>
    Else,

    /// <summary><c>O100 endif</c>.</summary>
    EndIf,

    /// <summary><c>O100 repeat [count]</c>.</summary>
    Repeat,

    /// <summary><c>O100 endrepeat</c>.</summary>
    EndRepeat,

    /// <summary>A call: <c>M98 P100 L2</c>, <c>O100 call</c> or <c>G65 P100 X5</c>.</summary>
    Call,

    /// <summary>A return: <c>M99</c> (or <c>O100 return</c>) — the end of a subroutine's body.</summary>
    Return,

    /// <summary>
    /// A flow word this build does not expand (DO/END, GOTO, BREAK, CONTINUE, ALARM, ERROR) or a call
    /// it cannot read (M97 P…, an M98 with no P, a G65 with no P). Reported, then left to the parser.
    /// </summary>
    Unsupported,
}

/// <summary>A source line as the flow scanner reads it.</summary>
/// <param name="Kind">What the line does to the order of the run.</param>
/// <param name="Label">O-word label, or the P word of a call; 0 when the line names none.</param>
/// <param name="Repeats">How many times a call runs its body (the L word); 1 when it says nothing.</param>
/// <param name="Expression">Condition of a while/if/elseif, count of a repeat, as the program wrote it.</param>
/// <param name="Arguments">
/// The argument words of a macro call (G65), by letter, as the block wrote them — text rather than
/// numbers, because an argument may be an expression (<c>G65 P1000 X[#1+2]</c>) that is only worth
/// reading where the call is reached.
/// </param>
internal readonly record struct GCodeFlowMarker(
    GCodeFlowKind Kind,
    int Label = 0,
    int Repeats = 1,
    string? Expression = null,
    IReadOnlyDictionary<char, string>? Arguments = null)
{
    /// <summary>A block the program runs where it stands.</summary>
    public static GCodeFlowMarker Ordinary => new(GCodeFlowKind.Ordinary);

    /// <summary>A flow word with nothing else to carry.</summary>
    public static GCodeFlowMarker Of(GCodeFlowKind kind) => new(kind);
}
