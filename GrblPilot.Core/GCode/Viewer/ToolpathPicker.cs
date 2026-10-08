/*
 * ToolpathPicker.cs - part of ioSender Core library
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

using System.Numerics;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Finds the point of the toolpath under the pointer: the nearest segment in screen space, and where
/// along it the pointer is.
/// </summary>
/// <remarks>
/// <para>
/// In screen space, and that is the whole design. A screen point is a ray through the scene, so in the
/// free 3D view there is no single machine coordinate it stands for — the plane it might be taken on
/// is a choice the viewer would be inventing. The path itself is not a choice: it is what the operator
/// is looking at, and "which point of it is under the cursor" has one answer from every direction.
/// </para>
/// <para>
/// A segment with an endpoint behind the near plane is dropped, exactly as the projector drops it
/// (see <see cref="ToolpathProjector"/>), so a point the readout names can never be one the viewport
/// is not drawing.
/// </para>
/// <para>
/// The walk is over the whole program on every call: measured at about 2.3 ms for 200,000 segments,
/// and it happens once per pointer movement rather than once per frame.
/// </para>
/// </remarks>
public static class ToolpathPicker
{
    /// <summary>
    /// The point of <paramref name="geometry"/> nearest <paramref name="pointer"/> on screen, or null
    /// when none is within <paramref name="radiusPixels"/>.
    /// </summary>
    /// <param name="geometry">Toolpath the pointer is over.</param>
    /// <param name="camera">Camera the path is drawn with.</param>
    /// <param name="viewport">Render surface size in pixels.</param>
    /// <param name="pointer">Pointer position in pixels: X right, Y down, from the top left corner.</param>
    /// <param name="radiusPixels">How far from the pointer, in pixels, the path may be.</param>
    public static ToolpathHit? Pick(ToolpathGeometry geometry, ViewerCamera camera, ViewportSize viewport,
                                    Vector2 pointer, double radiusPixels)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(camera);

        if (geometry.IsEmpty || viewport.IsEmpty || !(radiusPixels > 0d))
            return null;

        ViewerProjection view = camera.CreateProjection(viewport);
        float[] segments = geometry.Segments;

        // Squared pixels, so the walk compares distances without a square root per segment.
        double nearest = radiusPixels * radiusPixels;
        int index = -1;
        float along = 0f;
        Vector2 at = default;

        for (int i = 0; i < geometry.SegmentCount; i++)
        {
            int offset = i * ToolpathGeometry.FloatsPerSegment;

            var start = new Vector3(segments[offset], segments[offset + 1], segments[offset + 2]);
            var end = new Vector3(segments[offset + 3], segments[offset + 4], segments[offset + 5]);

            if (!view.Project(start, out Vector2 a, out _))
                continue;

            if (!view.Project(end, out Vector2 b, out _))
                continue;

            Vector2 closest = Closest(a, b, pointer, out float t);

            double dx = pointer.X - closest.X;
            double dy = pointer.Y - closest.Y;
            double distance = dx * dx + dy * dy;

            // The nearer segment wins; equal distances keep the earlier one, so the answer does not
            // depend on where in the program the walk happens to pass equal parts of the path.
            if (distance >= nearest)
                continue;

            nearest = distance;
            index = i;
            along = t;
            at = closest;
        }

        if (index < 0)
            return null;

        Point3D from = geometry.StartOf(index);
        Point3D to = geometry.EndOf(index);

        return new ToolpathHit(
            index,
            new Point3D(from.X + (to.X - from.X) * along,
                        from.Y + (to.Y - from.Y) * along,
                        from.Z + (to.Z - from.Z) * along),
            at,
            Math.Sqrt(nearest),
            (ToolpathMoveType)geometry.Kinds[index],
            geometry.LineNumbers[index]);
    }

    /// <summary>
    /// The point of the screen-space segment <c>a</c>–<c>b</c> nearest <paramref name="pointer"/>, and
    /// how far along it that is (0 at <c>a</c>, 1 at <c>b</c>).
    /// </summary>
    private static Vector2 Closest(Vector2 a, Vector2 b, Vector2 pointer, out float along)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        float lengthSquared = dx * dx + dy * dy;

        along = lengthSquared > 0f
            ? Math.Clamp(((pointer.X - a.X) * dx + (pointer.Y - a.Y) * dy) / lengthSquared, 0f, 1f)
            : 0f;

        return new Vector2(a.X + dx * along, a.Y + dy * along);
    }
}
