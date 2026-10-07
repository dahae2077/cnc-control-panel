/*
 * LatheProfileMath.cs - part of ioSender Core library
 *
 * The arithmetic a bar's outline is cut with: read it at a Z, bring it down to a line, or take its
 * free end back to a face.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Works on the upper-half outline of a lathe workpiece: a polyline of (Z, diameter) points in
/// ascending Z.
/// </summary>
/// <remarks>
/// <para>
/// Cutting material away is a <b>clamp</b>: over the stretch of Z the tool passes through, the
/// outline is brought down to the line the cut aims at and left alone everywhere else. Every
/// operation the console offers is that one move — a turning pass is a clamp down to a taper, a
/// groove is a clamp down to its core over the band the tool plunges through, a thread is a clamp
/// down to the V — which is why one routine cuts all of them and the picture cannot disagree with
/// the program about what was removed.
/// </para>
/// <para>
/// The walk is <b>segment by segment</b>, not point by point, and that is what puts the walls in the
/// right place: where a cut begins or ends the tool leaves a face square across the work, so the
/// outline steps straight down there instead of ramping from the last untouched point. Walking
/// segments is also what keeps a wall that is already there (a shoulder) from being read as the
/// material on the wrong side of it.
/// </para>
/// <para>
/// Breakpoints are kept, never sampled: a clamped stretch stays exactly straight between the points
/// that bound it, so a drawn face is the face the cut leaves. Points that say nothing — two of them
/// on one spot, or three in a line — are dropped, so an outline is only ever as long as the shape it
/// draws and a cut that removes nothing leaves the outline exactly as it was.
/// </para>
/// </remarks>
internal static class LatheProfileMath
{
    /// <summary>Slack for comparing Z positions, in millimetres.</summary>
    public const double Tolerance = 1e-9;

    /// <summary>
    /// The height of a polyline at <paramref name="z"/>: interpolated between its points, and held
    /// flat at the value of the nearest end outside it.
    /// </summary>
    /// <remarks>
    /// On a wall the value of the stretch <em>ending</em> there is the one returned, so a caller that
    /// wants the other side asks for a Z just past it. That is the reading a drawing takes.
    /// </remarks>
    public static double At(IReadOnlyList<LatheProfilePoint> points, double z)
    {
        if (points.Count == 0)
            return 0;

        if (z <= points[0].Z)
            return points[0].Diameter;

        if (z >= points[^1].Z)
            return points[^1].Diameter;

        for (int index = 1; index < points.Count; index++)
        {
            LatheProfilePoint before = points[index - 1];
            LatheProfilePoint after = points[index];

            if (z > after.Z)
                continue;

            return OnSegment(before, after, z);
        }

        return points[^1].Diameter;
    }

    /// <summary>
    /// Take the free end back to <paramref name="zMax"/>: everything nearer the tailstock than that is
    /// gone, and the face left behind is a clean cut across it.
    /// </summary>
    public static List<LatheProfilePoint> Keep(IReadOnlyList<LatheProfilePoint> points, double zMax)
    {
        var kept = new List<LatheProfilePoint>(points.Count + 1);

        foreach (LatheProfilePoint point in points)
        {
            if (point.Z >= zMax - Tolerance)
                break;

            kept.Add(point);
        }

        if (kept.Count == 0)
            return kept;

        kept.Add(new LatheProfilePoint(zMax, At(points, zMax)));

        return Tidy(kept);
    }

    /// <summary>
    /// Bring the outline down to <paramref name="target"/> over <c>[zFrom, zTo]</c> — the material a
    /// pass removes — and leave it as it was outside that stretch.
    /// </summary>
    public static List<LatheProfilePoint> Clamp(IReadOnlyList<LatheProfilePoint> points,
                                               double zFrom, double zTo,
                                               IReadOnlyList<LatheProfilePoint> target) =>
        Cut(points, zFrom, zTo, target, lower: true);

    /// <summary>
    /// Open a hole out to <paramref name="target"/> over <c>[zFrom, zTo]</c> — the same cut the outside
    /// gets, taken the other way, because a bore grows where the outside shrinks.
    /// </summary>
    public static List<LatheProfilePoint> Widen(IReadOnlyList<LatheProfilePoint> points,
                                                double zFrom, double zTo,
                                                IReadOnlyList<LatheProfilePoint> target) =>
        Cut(points, zFrom, zTo, target, lower: false);

    /// <summary>
    /// The outline of a 60° external thread over <paramref name="length"/>, from the free end back:
    /// crest, root, crest … at half a pitch a step, and a whole crest at each end.
    /// </summary>
    /// <param name="length">How far the thread runs from the free end.</param>
    /// <param name="diameter">The thread's nominal (crest) diameter.</param>
    /// <param name="height">How far the root stands below the crest.</param>
    /// <param name="pitch">The thread's pitch; the form turns over every half of one.</param>
    public static List<LatheProfilePoint> V(double length, double diameter, double height, double pitch)
    {
        double root = Math.Max(0, diameter - 2.0 * height);
        var form = new List<LatheProfilePoint> { new(-length, diameter) };
        double half = pitch / 2.0;

        if (half > Tolerance)
        {
            bool atRoot = true;

            for (double z = -length + half; z < -Tolerance; z += half)
            {
                form.Add(new(z, atRoot ? root : diameter));
                atRoot = !atRoot;
            }
        }

        form.Add(new(0, diameter));
        return form;
    }

    // ── The cut itself ──────────────────────────────────

    /// <summary>
    /// The one cut: walk the outline segment by segment, bring the part inside <c>[zFrom, zTo]</c> to
    /// the target (whichever side of it <paramref name="lower"/> asks for), and keep everything else.
    /// </summary>
    private static List<LatheProfilePoint> Cut(IReadOnlyList<LatheProfilePoint> points,
                                               double zFrom, double zTo,
                                               IReadOnlyList<LatheProfilePoint> target, bool lower)
    {
        if (points.Count < 2 || target.Count < 2)
            return new List<LatheProfilePoint>(points);

        double lo = Math.Min(zFrom, zTo);
        double hi = Math.Max(zFrom, zTo);
        var result = new List<LatheProfilePoint>(points.Count + target.Count + 4) { points[0] };
        var cut = false;

        for (int index = 1; index < points.Count; index++)
        {
            LatheProfilePoint before = points[index - 1];
            LatheProfilePoint after = points[index];

            if (after.Z <= lo + Tolerance || before.Z >= hi - Tolerance)
            {
                result.Add(after);
                continue;
            }

            cut = true;

            double from = Math.Max(before.Z, lo);
            double to = Math.Min(after.Z, hi);

            // The face the cut leaves at its near end: the material as it was, then as the tool left
            // it. Two points on one Z is what a wall is.
            if (from > before.Z + Tolerance)
                result.Add(new LatheProfilePoint(from, OnSegment(before, after, from)));

            foreach (double z in Breakpoints(target, from, to))
            {
                double material = OnSegment(before, after, z);
                double aim = At(target, z);

                result.Add(new LatheProfilePoint(z, lower ? Math.Min(material, aim) : Math.Max(material, aim)));
            }

            // The face at the far end of the cut, if it stops before this segment does: the material as
            // the tool left it, then as it was. That second point is what keeps the wall square —
            // without it the outline would ramp from the cut up to the next point.
            if (to < after.Z - Tolerance)
            {
                result.Add(new LatheProfilePoint(to, OnSegment(before, after, to)));
                result.Add(after);
            }
        }

        return cut ? Tidy(result) : new List<LatheProfilePoint>(points);
    }

    /// <summary>Where a straight segment stands at <paramref name="z"/>.</summary>
    private static double OnSegment(LatheProfilePoint before, LatheProfilePoint after, double z)
    {
        double span = after.Z - before.Z;

        return span <= Tolerance
            ? Math.Min(before.Diameter, after.Diameter)
            : before.Diameter + (after.Diameter - before.Diameter) * (z - before.Z) / span;
    }

    /// <summary>
    /// Every Z a clamped stretch has to be broken at: its two ends, and the target's own points
    /// between them. The outline's points need no breaking — the walk is already at them.
    /// </summary>
    private static List<double> Breakpoints(IReadOnlyList<LatheProfilePoint> target, double lo, double hi)
    {
        var ends = new List<double>(target.Count + 2) { lo, hi };

        foreach (LatheProfilePoint point in target)
        {
            if (point.Z > lo + Tolerance && point.Z < hi - Tolerance)
                ends.Add(point.Z);
        }

        ends.Sort();

        var unique = new List<double>(ends.Count);

        foreach (double z in ends)
        {
            if (unique.Count == 0 || z - unique[^1] > Tolerance)
                unique.Add(z);
        }

        return unique;
    }

    /// <summary>
    /// The outline with its empty points taken out: two on one spot are one point, and a point that
    /// lies on the straight line between its neighbours says nothing and goes. A wall is not
    /// collinear with anything — its two points share a Z — so it survives.
    /// </summary>
    private static List<LatheProfilePoint> Tidy(List<LatheProfilePoint> points)
    {
        var once = new List<LatheProfilePoint>(points.Count);

        foreach (LatheProfilePoint point in points)
        {
            if (once.Count == 0 || !Same(once[^1], point))
                once.Add(point);
        }

        if (once.Count < 3)
            return once;

        var tidy = new List<LatheProfilePoint>(once.Count) { once[0] };

        for (int index = 1; index < once.Count - 1; index++)
        {
            LatheProfilePoint before = tidy[^1];
            LatheProfilePoint here = once[index];
            LatheProfilePoint after = once[index + 1];

            bool between = here.Z > before.Z + Tolerance && here.Z < after.Z - Tolerance;

            if (between && Math.Abs(OnSegment(before, after, here.Z) - here.Diameter) <= Tolerance)
                continue;

            tidy.Add(here);
        }

        tidy.Add(once[^1]);
        return tidy;
    }

    /// <summary>Whether two points are the same point.</summary>
    private static bool Same(LatheProfilePoint a, LatheProfilePoint b) =>
        Math.Abs(a.Z - b.Z) <= Tolerance && Math.Abs(a.Diameter - b.Diameter) <= Tolerance;
}
