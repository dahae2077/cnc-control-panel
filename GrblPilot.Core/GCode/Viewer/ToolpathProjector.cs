/*
 * ToolpathProjector.cs - part of ioSender Core library
 *
 * v0.04 / 2026-10-07 / Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Projects toolpath geometry into screen space, trims it to what the view can show, and drops the rest.
/// <para>
/// The work per frame is one transform, one clip and a few comparisons per segment, with no allocation:
/// the caller owns a <see cref="ToolpathProjection"/> that is reused.
/// </para>
/// </summary>
/// <remarks>
/// A segment with an endpoint behind the near plane is dropped rather than clipped. That is the only
/// case where a partially visible move is lost, and it only happens once the camera is inside the
/// toolpath; a near-plane clip can be added here later without touching callers.
/// </remarks>
public static class ToolpathProjector
{
    /// <summary>Segments shorter than this in pixels are invisible and skipped.</summary>
    private const float MinScreenLength = 0.01f;

    /// <summary>
    /// One index in this many is measured when pricing a frame. The budget is an estimate — it only has
    /// to be close — and a full walk of a program with hundreds of thousands of moves would cost a frame
    /// of its own.
    /// </summary>
    private const int ProbeStep = 8;

    /// <summary>
    /// How many segments to step over so that a frame draws about <paramref name="pixelBudget"/> pixels
    /// of path.
    /// </summary>
    /// <param name="geometry">Toolpath the frame would draw.</param>
    /// <param name="camera">Camera the frame is drawn with.</param>
    /// <param name="viewport">Render surface size in pixels.</param>
    /// <param name="pixelBudget">Roughly how much screen length the frame may draw; 0 draws everything.</param>
    /// <remarks>
    /// The budget is counted in pixels because the length of the path handed to the drawing engine is
    /// what a frame costs — not the number of segments, and not the number of figures. Measured
    /// (2026-10-07, turning the 100x100 facing sample in the production canvas): 2,961 moves covering
    /// 137,000 px of screen came to 150 ms a frame, 6.6 FPS, while a 50,000-move serpentine thinned to
    /// 7,000 px held the 60 Hz cap. Both are a few thousand segments, so a budget counted in segments
    /// never bit and the facing sample was drawn in full on every frame — which is also what a running
    /// job pays, since a job draws the same way.
    /// </remarks>
    public static int StrideForLength(ToolpathGeometry geometry, ViewerCamera camera,
        ViewportSize viewport, int pixelBudget)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(camera);

        if (pixelBudget < 1 || geometry.IsEmpty || viewport.IsEmpty)
            return 1;

        ViewerProjection view = camera.CreateProjection(viewport);
        float[] segments = geometry.Segments;
        double length = 0d;

        for (int index = 0; index < geometry.SegmentCount; index += ProbeStep)
        {
            int offset = index * ToolpathGeometry.FloatsPerSegment;

            var start = new Vector3(segments[offset], segments[offset + 1], segments[offset + 2]);
            var end = new Vector3(segments[offset + 3], segments[offset + 4], segments[offset + 5]);

            if (!view.Project(start, out Vector2 a, out _))
                continue;

            if (!view.Project(end, out Vector2 b, out _))
                continue;

            if (!Clip(ref a, ref b, viewport) || IsSubPixel(a, b))
                continue;

            double dx = a.X - b.X;
            double dy = a.Y - b.Y;

            length += Math.Sqrt(dx * dx + dy * dy);
        }

        length *= ProbeStep;

        return length <= pixelBudget ? 1 : (int)Math.Ceiling(length / pixelBudget);
    }

    /// <summary>
    /// Fill <paramref name="projection"/> with the visible part of <paramref name="geometry"/>.
    /// </summary>
    /// <param name="geometry">Toolpath in machine coordinates.</param>
    /// <param name="camera">Camera to project with.</param>
    /// <param name="viewport">Render surface size in pixels.</param>
    /// <param name="executedSegmentCount">
    /// How many leading segments the controller has executed. They are emitted again into
    /// the executed buffer so the view can overlay them in the highlight colour.
    /// </param>
    /// <param name="projection">Buffer to fill; its previous contents are discarded.</param>
    /// <param name="stride">
    /// Emit one segment every <paramref name="stride"/> segments, from
    /// <see cref="StrideForLength"/>. 1 draws everything, which is what a frame the camera has settled
    /// on must do.
    /// </param>
    /// <param name="from">First segment of the program to emit.</param>
    /// <param name="to">
    /// One past the last segment to emit, or -1 for the rest of the program. A slice of a large path is
    /// drawn this way, one slice a frame, so the frame the camera settles on never costs what the whole
    /// path costs (see <c>ToolpathCanvas.DrawToolpath</c>).
    /// </param>
    /// <param name="slice">
    /// What of the path is drawn: everything on one side of a plane (see <see cref="ToolpathSlice"/>).
    /// </param>
    /// <param name="envelope">
    /// The machine's travel, or null while it is unknown. Moves that leave it are emitted again into
    /// <see cref="ToolpathProjection.Outside"/>, which is what the view draws in the alarm colour.
    /// </param>
    /// <param name="pickedLine">
    /// The program line the listing has picked, or 0 while none is. Its move is emitted again into
    /// <see cref="ToolpathProjection.Picked"/>, which the view draws over everything else.
    /// </param>
    public static void Project(ToolpathGeometry geometry, ViewerCamera camera,
        ViewportSize viewport, int executedSegmentCount, ToolpathProjection projection,
        int stride = 1, int from = 0, int to = -1, ToolpathSlice slice = default,
        GcodeBoundingBox? envelope = null, uint pickedLine = 0)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(projection);

        projection.Clear();

        if (geometry.IsEmpty || viewport.IsEmpty)
            return;

        int executed = Math.Clamp(executedSegmentCount, 0, geometry.SegmentCount);
        float[] segments = geometry.Segments;

        if (stride < 1)
            stride = 1;

        int last = to < 0 ? geometry.SegmentCount : Math.Min(to, geometry.SegmentCount);
        int first = Math.Clamp(from, 0, last);

        // One projection for the whole frame. Projecting through the camera point by point would
        // rebuild the view matrix — and its trigonometry — for each of the two points a segment
        // costs, which on a large program costs more than drawing the path does (see
        // ViewerProjection).
        ViewerProjection view = camera.CreateProjection(viewport);

        for (int index = first; index < last; index += stride)
        {
            int offset = index * ToolpathGeometry.FloatsPerSegment;

            var start = new Vector3(segments[offset], segments[offset + 1], segments[offset + 2]);
            var end = new Vector3(segments[offset + 3], segments[offset + 4], segments[offset + 5]);

            // The slice cuts a crossing move at the plane rather than dropping it whole, so the path ends
            // where the operator's plane stands and not somewhere short of it (see ToolpathSlice).
            if (!slice.Clip(start, end, out Vector3 clipStart, out Vector3 clipEnd))
                continue;

            if (!view.Project(clipStart, out Vector2 a, out _))
                continue;

            if (!view.Project(clipEnd, out Vector2 b, out _))
                continue;

            if (!Clip(ref a, ref b, viewport) || IsSubPixel(a, b))
                continue;

            // The machine's travel is read from the move's own endpoints, not from the part of it the slice
            // leaves: a move the machine cannot reach does so whatever the operator's plane cuts off it.
            if (envelope is { } travel
                && (TravelLimits.IsOutside(travel, start.X, start.Y, start.Z)
                    || TravelLimits.IsOutside(travel, end.X, end.Y, end.Z)))
            {
                projection.AddOutside(a.X, a.Y, b.X, b.Y);
            }

            switch ((ToolpathMoveType)geometry.Kinds[index])
            {
                case ToolpathMoveType.Cut:
                    projection.AddCut(a.X, a.Y, b.X, b.Y);
                    break;

                case ToolpathMoveType.Rapid:
                    projection.AddRapid(a.X, a.Y, b.X, b.Y);
                    break;

                case ToolpathMoveType.Retract:
                    projection.AddRetract(a.X, a.Y, b.X, b.Y);
                    break;

                default:
                    break;
            }

            if (index < executed)
                projection.AddExecuted(a.X, a.Y, b.X, b.Y);

            // The move of the line the operator picked in the listing is drawn where it is, over whatever
            // else it is: the operator asked to see that move on the path (see
            // <c>GCodeViewerViewModel.HighlightedLine</c>).
            if (pickedLine != 0 && geometry.LineNumbers[index] == pickedLine)
                projection.AddPicked(a.X, a.Y, b.X, b.Y);
        }
    }

    /// <summary>
    /// Trim the segment to the viewport, or false when none of it is inside.
    /// </summary>
    /// <remarks>
    /// This is what keeps a frame affordable, and it is not obvious why: the engine is charged for the
    /// segment it is handed, whatever it then paints. At a zoom a single 106 mm pass projects to about
    /// 16,000 px, and three dozen of them cost a frame of their own — measured at 5.9 FPS with the whole
    /// segments submitted, whatever the drawing budget said, because the budget was counting those
    /// lengths as well.
    /// </remarks>
    private static bool Clip(ref Vector2 a, ref Vector2 b, ViewportSize viewport)
    {
        float dx = b.X - a.X;
        float dy = b.Y - a.Y;
        float from = 0f;
        float to = 1f;

        if (!ClipEdge(-dx, a.X, ref from, ref to))
            return false;

        if (!ClipEdge(dx, (float)viewport.Width - a.X, ref from, ref to))
            return false;

        if (!ClipEdge(-dy, a.Y, ref from, ref to))
            return false;

        if (!ClipEdge(dy, (float)viewport.Height - a.Y, ref from, ref to))
            return false;

        Vector2 start = a;
        Vector2 end = b;

        if (to < 1f)
            end = new Vector2(a.X + dx * to, a.Y + dy * to);

        if (from > 0f)
            start = new Vector2(a.X + dx * from, a.Y + dy * from);

        a = start;
        b = end;

        return true;
    }

    /// <summary>One edge of the clip: Liang–Barsky's parametric trim.</summary>
    private static bool ClipEdge(float p, float q, ref float from, ref float to)
    {
        if (p == 0f)
            return q >= 0f;

        float t = q / p;

        if (p < 0f)
        {
            if (t > to)
                return false;

            if (t > from)
                from = t;

            return true;
        }

        if (t < from)
            return false;

        if (t < to)
            to = t;

        return true;
    }

    private static bool IsSubPixel(Vector2 a, Vector2 b) =>
        MathF.Abs(a.X - b.X) < MinScreenLength && MathF.Abs(a.Y - b.Y) < MinScreenLength;
}
