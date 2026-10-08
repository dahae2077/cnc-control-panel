/*
 * ToolpathMotion.cs - part of ioSender Core library
 *
 * v0.02 / 2026-10-05 / Io Engineering (Terje Io)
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
/// Geometry maths the viewer needs to follow the tool along the path: a point between two
/// machine positions, and how far a reported position is from a segment.
/// </summary>
/// <remarks>
/// The tool marker is driven by the coordinates the controller reports (see
/// <c>GCodeViewerViewModel</c>): a report says where the machine is, and the marker is
/// interpolated to it so motion stays smooth between two reports. Both directions are also the
/// inputs of <see cref="ToolpathProgress"/>, which turns the same reports into "how far along the
/// path the machine has got".
/// </remarks>
public static class ToolpathMotion
{
    /// <summary>Interpolate between two points, with <paramref name="progress"/> clamped to 0..1.</summary>
    public static Point3D PositionOnSegment(Point3D start, Point3D end, double progress)
    {
        double t = Math.Clamp(progress, 0d, 1d);

        return new Point3D(
            start.X + (end.X - start.X) * t,
            start.Y + (end.Y - start.Y) * t,
            start.Z + (end.Z - start.Z) * t);
    }

    /// <summary>Distance from <paramref name="point"/> to the segment, in the geometry's units.</summary>
    /// <remarks>
    /// The segment is what matters, not its endpoints: a machine part way along a long cut is on
    /// the path, and comparing against endpoints alone would call it "off the path" for the whole
    /// move.
    /// </remarks>
    public static double DistanceToSegment(Point3D start, Point3D end, Point3D point)
    {
        double dx = end.X - start.X;
        double dy = end.Y - start.Y;
        double dz = end.Z - start.Z;
        double lengthSquared = dx * dx + dy * dy + dz * dz;

        if (lengthSquared <= 0d)
            return Distance(start, point);

        // Projection of the point onto the segment, clamped to it.
        double t = ((point.X - start.X) * dx + (point.Y - start.Y) * dy + (point.Z - start.Z) * dz)
                   / lengthSquared;
        t = Math.Clamp(t, 0d, 1d);

        return Distance(new Point3D(start.X + dx * t, start.Y + dy * t, start.Z + dz * t), point);
    }

    /// <summary>Straight-line distance between two points.</summary>
    public static double Distance(Point3D a, Point3D b)
    {
        double dx = b.X - a.X;
        double dy = b.Y - a.Y;
        double dz = b.Z - a.Z;

        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    /// <summary>
    /// How far the moves of one kind travel in total, in millimetres.
    /// </summary>
    /// <param name="geometry">Toolpath to measure.</param>
    /// <param name="moveType">Kind of move to add up.</param>
    /// <remarks>
    /// What the viewer's readout reports as the path's own statistics — how much of the program cuts and
    /// how much of it travels. Read off the stored segments rather than kept as the geometry is built: the
    /// geometry is already there, and a number nobody has asked for yet costs nothing to leave out.
    /// </remarks>
    public static double LengthOf(ToolpathGeometry geometry, ToolpathMoveType moveType)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        double total = 0d;
        int segments = geometry.SegmentCount;

        for (int index = 0; index < segments; index++)
        {
            if ((ToolpathMoveType)geometry.Kinds[index] != moveType)
                continue;

            total += Distance(geometry.StartOf(index), geometry.EndOf(index));
        }

        return total;
    }
}
