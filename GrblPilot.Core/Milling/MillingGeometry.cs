/*
 * MillingGeometry.cs - part of ioSender Core library
 *
 * The arithmetic a milling operation is worked out with — where the passes are, how deep each level
 * cuts, and whether the values can be cut at all.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The arithmetic behind a milling operation: the pass and level schedules, and the checks.
/// </summary>
/// <remarks>
/// Shared between the program's generator and the wizard's preview on purpose. The preview's whole claim
/// is that what is on screen is what will run, so the picture and the GCode have to agree about how many
/// levels there are, how wide the stepover is and where the tool goes. One copy of that arithmetic is
/// what stops the two from drifting apart — a preview that lies about the passes is worse than none.
/// </remarks>
internal static class MillingGeometry
{
    /// <summary>Slack for the accumulations in the pass and level lists, in millimetres.</summary>
    public const double Tolerance = 1e-9;

    /// <summary>
    /// Whether the values the operator entered can be cut: the operation's own dimensions are positive
    /// (a zero would be a silent no-op) as are the tool, the depth, the steps and the feeds.
    /// </summary>
    public static bool IsCuttable(MillingParameters p, params double[] dimensions) =>
        dimensions.All(value => value > 0)
        && p.ToolDiameter > 0
        && p.Depth > 0
        && p.StepDown > 0
        && p.StepOver > 0
        && p.FeedRate > 0
        && p.PlungeFeedRate > 0
        && p.SafeZ >= 0
        && p.SpindleRpm >= 0;

    /// <summary>
    /// Positions from <paramref name="from"/> to <paramref name="to"/> no further apart than
    /// <paramref name="step"/>, with both ends included.
    /// </summary>
    /// <remarks>
    /// A step that does not divide the span evenly ends on <paramref name="to"/> rather than short of it,
    /// so the last pass always reaches the edge it was asked to cover.
    /// </remarks>
    public static IReadOnlyList<double> Steps(double from, double to, double step)
    {
        var stops = new List<double> { from };

        for (double value = from + step; value < to - Tolerance; value += step)
            stops.Add(value);

        if (stops[^1] < to - Tolerance)
            stops.Add(to);

        return stops;
    }

    /// <summary>
    /// The depths to cut at, from one step down to <paramref name="depth"/> inclusive.
    /// </summary>
    /// <remarks>
    /// The last level is the full depth, not the last multiple of the step: a step that does not divide
    /// the depth evenly leaves a thin final pass instead of coming up short of it.
    /// </remarks>
    public static IReadOnlyList<double> Levels(double depth, double stepDown)
    {
        var levels = new List<double>();

        for (double z = stepDown; z < depth - Tolerance; z += stepDown)
            levels.Add(Math.Round(z, 6));

        levels.Add(depth);
        return levels;
    }
}
