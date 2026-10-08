/*
 * IGCodeProgramCompiler.cs - part of ioSender Core library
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

/// <summary>
/// Reads a program the way the controller will run it — the flow included: subroutines expanded where
/// they are called, loops unrolled, conditionals resolved, and the program's parameters (#1, #&lt;name&gt;)
/// evaluated in the order the run reaches them.
/// </summary>
/// <remarks>
/// The sender has no use for this: it sends the lines as they are written and the controller does the
/// flow itself. What needs it is everything that has to say what the program will do before it runs —
/// the viewer's preview and the run's expected time.
/// </remarks>
public interface IGCodeProgramCompiler
{
    /// <summary>
    /// Compile a program into the blocks the controller will run, in order.
    /// </summary>
    /// <param name="lines">The program's lines, as read from the file.</param>
    /// <returns>
    /// The blocks, and anything that could not be expanded. A line that does not parse contributes
    /// nothing, exactly as it does for a viewer: the rest of the program still compiles.
    /// </returns>
    GCodeProgram Compile(IReadOnlyList<string> lines);
}
