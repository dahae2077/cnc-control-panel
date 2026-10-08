/*
 * GCodeFlowLimits.cs - part of ioSender Core library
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

namespace GrblPilot.Core.GCode.Program;

/// <summary>
/// How far a program may expand before the compiler gives up: the guard that keeps a program whose
/// loop never ends (or a subroutine that calls itself) from filling memory instead of reporting.
/// </summary>
/// <remarks>
/// The limits are generous rather than tight — a real program is expanded once and thrown away, and a
/// legitimate one may be much larger than its source (a loop of 100 lines run 1,000 times). They only
/// have to be reached by a program that will never finish.
/// </remarks>
public sealed record GCodeFlowLimits
{
    /// <summary>The limits a program is compiled with when none is given.</summary>
    public static GCodeFlowLimits Default { get; } = new();

    /// <summary>Most blocks one program may expand into.</summary>
    public int MaxBlocks { get; init; } = 2_000_000;

    /// <summary>Deepest nesting of calls, loops and conditionals a program may use.</summary>
    public int MaxDepth { get; init; } = 32;
}
