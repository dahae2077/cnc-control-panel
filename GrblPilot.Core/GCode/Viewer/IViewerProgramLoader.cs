/*
 * IViewerProgramLoader.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2025, Io Engineering (Terje Io)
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

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Turns the text of a program into the geometry a viewer draws: parse every line, emulate the
/// result, and collect it into one snapshot.
/// </summary>
/// <remarks>
/// Implementations must be safe to call from a background thread and must not share parser
/// state between calls; the viewer loads a file while the user keeps working.
/// </remarks>
public interface IViewerProgramLoader
{
    /// <summary>Build the toolpath for a whole program.</summary>
    /// <param name="lines">Program lines, as read from the file.</param>
    /// <param name="config">Viewer options that affect geometry.</param>
    /// <returns>
    /// A snapshot; <see cref="ToolpathGeometry.IsEmpty"/> when the program has no drawable move.
    /// </returns>
    ToolpathGeometry Load(IReadOnlyList<string> lines, IGCodeViewerConfig config);
}
