/*
 * TravelLimits.cs - part of ioSender Core library
 *
 * The moves of a loaded program that leave the machine's travel, so the viewer can say so before the
 * machine is asked to make them.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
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
/// A move of the loaded program that leaves the machine's travel: where it starts, which line it is, and
/// what kind of move it is.
/// </summary>
/// <param name="SegmentIndex">Position of the move in the toolpath, in program order.</param>
/// <param name="LineNumber">Program line the move came from.</param>
/// <param name="MoveType">What kind of move it is.</param>
/// <param name="Position">Where the move starts, in machine coordinates.</param>
public readonly record struct TravelOverrun(int SegmentIndex, uint LineNumber, ToolpathMoveType MoveType,
                                            Point3D Position);

/// <summary>
/// Where a loaded program leaves the machine's travel — the check behind painting those moves in the
/// alarm colour and naming them over the drawing.
/// </summary>
/// <remarks>
/// <para>
/// The envelope is the box the machine can reach, so a move is outside when <b>either</b> of its endpoints
/// is: the box is convex and a straight move between two points inside it stays inside it. That is the
/// whole test — sampling along the move would cost a frame of its own on a large program and answer no
/// differently.
/// </para>
/// <para>
/// Only X, Y and Z are read. The envelope the viewer draws is built from the machine's travel on those
/// three (<c>ViewerEnvelope</c>), and a toolpath has no others; the remaining axes of the box hold whatever
/// they were left at and mean nothing here.
/// </para>
/// </remarks>
public static class TravelLimits
{
    /// <summary>How many axes of the box are read: X, Y and Z.</summary>
    private const int AxisCount = 3;

    /// <summary>True when <paramref name="box"/> is a box at all — filled in and concluded.</summary>
    /// <remarks>
    /// An unconcluded box still holds its initial values (<c>Min</c> all <c>double.MaxValue</c>, <c>Max</c>
    /// all <c>double.MinValue</c>), against which every point is outside. Reading one would paint a whole
    /// program as an overrun before the controller has said how far the machine goes.
    /// </remarks>
    public static bool IsKnown(GcodeBoundingBox? box)
    {
        if (box is null)
            return false;

        for (int axis = 0; axis < AxisCount; axis++)
        {
            if (box.Max[axis] < box.Min[axis])
                return false;
        }

        return true;
    }

    /// <summary>True when the point is outside the box the machine can reach.</summary>
    /// <param name="envelope">The machine's travel; only X, Y and Z are read.</param>
    /// <param name="point">A point in machine coordinates.</param>
    public static bool IsOutside(GcodeBoundingBox envelope, Point3D point) =>
        IsOutside(envelope, point.X, point.Y, point.Z);

    /// <summary>The same, for a caller that holds the three axes rather than a point of its own.</summary>
    /// <param name="envelope">The machine's travel; only X, Y and Z are read.</param>
    /// <param name="x">X in machine coordinates.</param>
    /// <param name="y">Y in machine coordinates.</param>
    /// <param name="z">Z in machine coordinates.</param>
    public static bool IsOutside(GcodeBoundingBox envelope, double x, double y, double z) =>
        x < envelope.Min[0] || x > envelope.Max[0]
        || y < envelope.Min[1] || y > envelope.Max[1]
        || z < envelope.Min[2] || z > envelope.Max[2];

    /// <summary>
    /// The moves of <paramref name="geometry"/> whose endpoints leave <paramref name="envelope"/>, in
    /// program order. Empty while the envelope is unknown.
    /// </summary>
    /// <param name="geometry">The loaded toolpath.</param>
    /// <param name="envelope">The machine's travel, or null while it is not known.</param>
    public static IReadOnlyList<TravelOverrun> Overruns(ToolpathGeometry geometry, GcodeBoundingBox? envelope)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        if (!IsKnown(envelope) || geometry.IsEmpty)
            return [];

        GcodeBoundingBox box = envelope!;
        var overruns = new List<TravelOverrun>();
        int segments = geometry.SegmentCount;

        for (int index = 0; index < segments; index++)
        {
            Point3D start = geometry.StartOf(index);

            if (!IsOutside(box, start) && !IsOutside(box, geometry.EndOf(index)))
                continue;

            overruns.Add(new TravelOverrun(index, geometry.LineNumbers[index],
                (ToolpathMoveType)geometry.Kinds[index], start));
        }

        return overruns;
    }
}
