/*
 * IWorkOffsetSource.cs - part of ioSender Core library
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

using GrblPilot.Core.GCode.Tokens;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// The offset table the controller reported (its <c>$#</c> response): the work coordinate system
/// offsets, so the viewer can place a program where it will actually be cut instead of at the
/// origin, and the predefined positions a program can return to.
/// </summary>
public interface IWorkOffsetSource
{
    /// <summary>
    /// Offset of a work coordinate system in machine coordinates.
    /// </summary>
    /// <param name="coordinateSystem">1 for G54 through 9 for G59.3.</param>
    /// <returns>Zero when that system has not been read (yet).</returns>
    Point3D GetOffset(int coordinateSystem);

    /// <summary>
    /// The same offset with the rotary axes included — the four values a controller reports for a
    /// system in its <c>$#</c> response (X, Y, Z, A).
    /// </summary>
    /// <param name="coordinateSystem">1 for G54 through 9 for G59.3.</param>
    /// <returns>Zero axes when that system has not been read (yet).</returns>
    Point6D GetOffset6D(int coordinateSystem);

    /// <summary>
    /// Publish the offset of a coordinate system, the rotary axes as well as X/Y/Z, so a program
    /// reading <c>#5224</c> sees the A offset the controller reported.
    /// </summary>
    /// <param name="coordinateSystem">1 for G54 through 9 for G59.3.</param>
    /// <param name="offset">Machine coordinates of that system's origin.</param>
    void SetOffset(int coordinateSystem, Point6D offset);

    /// <summary>
    /// A predefined position the controller reported — where G28/G30 send the tool.
    /// </summary>
    /// <param name="index">1 for G28, 2 for G30.</param>
    /// <returns>Zero when that position has not been read (yet).</returns>
    Point3D GetPredefinedPosition(int index);

    /// <summary>
    /// Whether a response has been read from the controller at all.
    /// </summary>
    /// <remarks>
    /// A caller that has to tell "nothing read yet" from "the origin really is zero" asks this: the
    /// tool length offset is derived by subtracting the active system's origin, and before the read
    /// that subtraction would report the whole work offset as a tool offset.
    /// </remarks>
    bool HasOffsets { get; }
}
