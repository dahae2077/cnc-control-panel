/*
 * LatheMaterialBuilder.cs - part of ioSender Core library
 *
 * Takes each operation's cut off the bar: the material a lathe console has left after the steps it
 * has taken.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The one place a cut is taken off the material, worked out as a clamp of the bar's own outline.
/// </summary>
/// <remarks>
/// <para>
/// Every operation is "bring the work down to this line over this stretch of Z", which is what the
/// tool physically does — so one routine cuts all six and the console's picture cannot drift from
/// the program's schedule. Facing is the odd one out: it takes the free <em>end</em> back rather than
/// the outside down, which is the same move seen from the face.
/// </para>
/// <para>
/// A cut that cannot be made (a size that is not inside the bar, a length that has already been faced
/// away) leaves the material as it was instead of failing: the console refuses such a step before it
/// is ever run, and a picture is not the place to report it. Nothing here reads the feeds or the
/// spindle — those decide how the cut is made, not what is left.
/// </para>
/// </remarks>
public sealed class LatheMaterialBuilder : ILatheMaterialBuilder
{
    /// <inheritdoc />
    public LatheMaterial From(LatheStock stock) => LatheMaterial.From(stock);

    /// <inheritdoc />
    public LatheMaterial Apply(LatheMaterial material, LatheStep step, LatheParameters settings)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(settings);

        return step.Operation is LatheOperation operation
            ? Apply(material, operation, step.Over(settings))
            : material;
    }

    /// <inheritdoc />
    public LatheMaterial Apply(LatheMaterial material, LatheOperation operation,
                               LatheParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        if (!material.IsUsable)
            return material;

        return operation switch
        {
            LatheOperation.Facing => Face(material, parameters),
            LatheOperation.Turning => Turn(material, parameters.StartDiameter,
                parameters.EndDiameter, parameters.Length),
            LatheOperation.Profiling => Turn(material, parameters.EndDiameter,
                parameters.EndDiameter, parameters.Length),
            LatheOperation.Grooving => Groove(material, parameters),
            LatheOperation.Boring => Bore(material, parameters),
            LatheOperation.Threading => Thread(material, parameters),

            _ => material,
        };
    }

    // ── The cuts ────────────────────────────────────────

    /// <summary>Facing takes the free end back by the depth: the bar just gets shorter.</summary>
    private static LatheMaterial Face(LatheMaterial material, LatheParameters p)
    {
        if (p.Depth <= 0)
            return material;

        double face = -p.Depth;

        // The face is already behind where this pass would stop, so there is nothing left to take.
        if (material.FreeZ <= face + LatheProfileMath.Tolerance)
            return material;

        return material with
        {
            Profile = LatheProfileMath.Keep(material.Profile, face),
            Bore = material.Bore.Count >= 2 ? LatheProfileMath.Keep(material.Bore, face) : material.Bore,
        };
    }

    /// <summary>
    /// Turning brings the outside down to a line over a length: two diameters to make a straight cut
    /// or a taper, and the same one twice for a step.
    /// </summary>
    private static LatheMaterial Turn(LatheMaterial material, double start, double end, double length)
    {
        if (start <= 0 || end <= 0 || length <= 0)
            return material;

        IReadOnlyList<LatheProfilePoint> line = [new(-length, end), new(0, start)];

        return material with { Profile = LatheProfileMath.Clamp(material.Profile, -length, 0, line) };
    }

    /// <summary>
    /// A groove is a clamp over the band the tool plunges through. A core of zero is a parting cut:
    /// the same move, taken all the way to the axis.
    /// </summary>
    private static LatheMaterial Groove(LatheMaterial material, LatheParameters p)
    {
        if (p.Length <= 0 || p.GrooveWidth <= 0 || p.ToolWidth <= 0)
            return material;

        double near = -p.Length;
        double far = -(p.Length + p.GrooveWidth);
        double core = Math.Max(0, p.TargetDiameter);
        IReadOnlyList<LatheProfilePoint> band = [new(far, core), new(near, core)];

        return material with { Profile = LatheProfileMath.Clamp(material.Profile, far, near, band) };
    }

    /// <summary>
    /// Boring opens the hole out to the finished size as far as the pass reaches. The hole always
    /// opens at the free end and is cut from the mouth back, so what a pass covers is the pass's own
    /// size — no step of the hole that was there is left inside it — and what the pass does not reach
    /// is left alone.
    /// </summary>
    private static LatheMaterial Bore(LatheMaterial material, LatheParameters p)
    {
        if (p.TargetDiameter <= 0 || p.Length <= 0)
            return material;

        double mouth = material.FreeZ;
        double bottom = -p.Length;

        if (mouth - bottom <= LatheProfileMath.Tolerance)
            return material;

        IReadOnlyList<LatheProfilePoint> hole =
            [new(bottom, p.TargetDiameter), new(mouth, p.TargetDiameter)];

        if (material.Bore.Count < 2)
            return material with { Bore = hole };

        // The hole that was already there, carried back to the deepest the new pass goes. In front of
        // the old hole there was none, so the line starts on the axis and the pass opens the new
        // stretch from there — filling it flat at the old hole's size would leave a step inside a
        // hole that has just been bored past it.
        double deepest = Math.Min(bottom, material.Bore[0].Z);
        var existing = new List<LatheProfilePoint>(material.Bore);

        if (existing[0].Z > deepest + LatheProfileMath.Tolerance)
            existing.Insert(0, new LatheProfilePoint(deepest, 0));

        if (existing[^1].Z < mouth - LatheProfileMath.Tolerance)
            existing.Add(new LatheProfilePoint(mouth, existing[^1].Diameter));

        return material with { Bore = LatheProfileMath.Widen(existing, bottom, mouth, hole) };
    }

    /// <summary>
    /// A thread is a clamp down to its V: the passes cut the flank a little deeper each time, and what
    /// is left is the thread form at its full depth.
    /// </summary>
    private static LatheMaterial Thread(LatheMaterial material, LatheParameters p)
    {
        if (p.TargetDiameter <= 0 || p.Pitch <= 0 || p.Length <= 0)
            return material;

        IReadOnlyList<LatheProfilePoint> v = LatheProfileMath.V(
            p.Length, p.TargetDiameter, LatheGeometry.ThreadHeight(p.Pitch), p.Pitch);

        return material with
        {
            Profile = LatheProfileMath.Clamp(material.Profile, -p.Length, material.FreeZ, v),
        };
    }
}
