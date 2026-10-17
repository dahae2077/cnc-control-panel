/*
 * LatheGeometry.cs - part of ioSender Core library
 *
 * The arithmetic a lathe operation is worked out with — where the passes are, how deep each one
 * cuts, what the finished line is, and where the tool is clear of the work.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The arithmetic behind a lathe operation: the pass schedule, the finished line and the clearances.
/// </summary>
/// <remarks>
/// <para>
/// Shared between the program's generator and the wizard's preview on purpose. The preview's whole
/// claim is that what is on screen is what will run, so the picture and the GCode have to agree about
/// how many passes there are, which way they run and how deep each one goes. Keeping one copy of that
/// arithmetic is what stops the two from drifting apart — a preview that lies about the passes is
/// worse than none.
/// </para>
/// <para>
/// All diameters are diameters (X is programmed in diameter mode, <c>G7</c>), all lengths millimetres,
/// and Z runs negative away from the free end of the bar (<c>Z0</c> at the free end).
/// </para>
/// </remarks>
internal static class LatheGeometry
{
    /// <summary>Slack for the accumulations in the pass and level lists, in millimetres.</summary>
    public const double Tolerance = 1e-9;

    /// <summary>
    /// Radial height of a 60° ISO external thread as a fraction of its pitch — the standard
    /// <c>0.6134·P</c>, measured from the crest to the root.
    /// </summary>
    private const double ThreadHeightFactor = 0.6134;

    /// <summary>
    /// Whether the values the operator entered can be cut: every tool, feed, step and clearance has
    /// to be positive (a zero would be a silent no-op), and the spindle numbers cannot be negative.
    /// </summary>
    public static bool IsCuttable(LatheParameters p) =>
        p.FeedRate > 0
        && p.PlungeFeedRate > 0
        && p.StepDown > 0
        && p.Clearance > 0
        && p.SpindleRpm >= 0
        && p.SurfaceSpeed >= 0
        && p.MaxRpm >= 0;

    /// <summary>The X the tool is safe at, clear of work of <paramref name="diameter"/>.</summary>
    public static double SafeOutside(LatheParameters p, double diameter) => diameter + 2.0 * p.Clearance;

    /// <summary>
    /// The diameter the <b>finished</b> cut has at <paramref name="z"/>: the start diameter at Z0, the
    /// end diameter at Z-Length, and the straight line between them in between.
    /// </summary>
    public static double DiameterAt(LatheParameters p, double z) =>
        p.StartDiameter + (p.EndDiameter - p.StartDiameter) * (-z / p.Length);

    /// <summary>
    /// The depths to cut at, from one step down to <paramref name="depth"/> inclusive.
    /// </summary>
    /// <remarks>
    /// The last level is the full depth, not the last multiple of the step: a step that does not
    /// divide the depth evenly leaves a thin final pass instead of coming up short of it.
    /// </remarks>
    public static IReadOnlyList<double> Levels(double depth, double stepDown)
    {
        var levels = new List<double>();

        for (double z = stepDown; z < depth - Tolerance; z += stepDown)
            levels.Add(Math.Round(z, 6));

        levels.Add(depth);
        return levels;
    }

    /// <summary>The radial height of a 60° ISO external thread for <paramref name="pitch"/>.</summary>
    public static double ThreadHeight(double pitch) => ThreadHeightFactor * pitch;

    /// <summary>
    /// The cumulative radial infeed of each threading pass, from the first cut to the full thread
    /// height.
    /// </summary>
    /// <remarks>
    /// The passes keep the area each one cuts about equal — the classic square-root schedule, where
    /// pass <c>i</c> cuts to <c>h·√(i/n)</c> — so it is not the first pass that takes the deepest cut
    /// and breaks the tip off.
    /// </remarks>
    public static IReadOnlyList<double> ThreadDepths(double pitch, int passes)
    {
        double height = ThreadHeight(pitch);
        var depths = new List<double>(passes);

        for (int pass = 1; pass <= passes; pass++)
            depths.Add(pass == passes ? height : height * Math.Sqrt((double)pass / passes));

        return depths;
    }

    /// <summary>
    /// Where the grooving tool is plunged: one entry per tool width along the groove, each centred on
    /// its band and the last one flush with the far wall.
    /// </summary>
    public static IReadOnlyList<double> GroovePlunges(LatheParameters p)
    {
        double first = p.Length + p.ToolWidth / 2.0;
        double last = p.Length + p.GrooveWidth - p.ToolWidth / 2.0;
        var plunges = new List<double>();

        for (double centre = first; centre < last - Tolerance; centre += p.ToolWidth)
            plunges.Add(-centre);

        plunges.Add(-last);
        return plunges;
    }
}
