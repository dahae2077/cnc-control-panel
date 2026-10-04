/*
 * ToolpathMotion.cs - part of ioSender Core library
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
   contributors may be used to endorse or promote products derived from this
   software without specific prior written permission.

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

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Where the tool is on a move that is under way.
/// </summary>
/// <remarks>
/// A controller answers a move when it has taken the line, which on a long cut can be seconds
/// after the app handed it over, and many report their position only afterwards. The viewer
/// therefore draws the tool travelling along the move it has already sent, at the pace the
/// program's feed rate implies, and switches to the next move when the controller acknowledges
/// the line (see <c>GCodeViewerViewModel</c>).
/// </remarks>
public static class ToolpathMotion
{
    /// <summary>
    /// Position along segment <paramref name="index"/> after <paramref name="seconds"/>, in
    /// machine coordinates.
    /// </summary>
    /// <param name="geometry">Toolpath the segment belongs to.</param>
    /// <param name="index">Segment index; clamped to the geometry.</param>
    /// <param name="seconds">Time since the move was sent.</param>
    /// <returns>
    /// The point on the segment, or a zero point for an empty geometry. A segment with no
    /// estimated duration reports its end: the move is over as far as the viewer is concerned.
    /// </returns>
    public static Point3D PositionAt(ToolpathGeometry geometry, int index, double seconds)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        if (geometry.IsEmpty)
            return default;

        index = Math.Clamp(index, 0, geometry.SegmentCount - 1);

        Point3D start = geometry.StartOf(index);
        Point3D end = geometry.EndOf(index);
        double duration = geometry.DurationOf(index);

        if (duration <= 0d)
            return end;

        return PositionOnSegment(start, end, seconds / duration);
    }

    /// <summary>Interpolate between two points, with <paramref name="progress"/> clamped to 0..1.</summary>
    public static Point3D PositionOnSegment(Point3D start, Point3D end, double progress)
    {
        double t = Math.Clamp(progress, 0d, 1d);

        return new Point3D(
            start.X + (end.X - start.X) * t,
            start.Y + (end.Y - start.Y) * t,
            start.Z + (end.Z - start.Z) * t);
    }
}
