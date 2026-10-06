/*
 * MillingProgramGenerator.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Milling;

/// <summary>
/// Builds the GCode for a milling operation — the simple CAM behind the milling wizard.
/// </summary>
/// <remarks>
/// <para>
/// Everything is in millimetres and the program says so (<c>G21</c>), so a controller left in inch mode
/// still runs the wizard's numbers in the units they were entered in. X0 Y0 is the operator's own zero
/// (the corner of the area, or the centre of a round pocket) and Z0 is the top of the stock; every
/// cutting move is therefore at a negative Z.
/// </para>
/// <para>
/// The paths are the ones an operator would follow by hand. Facing and a rectangular pocket are a
/// raster: facing lifts between passes, because the tool runs half its diameter past the area's edge
/// and a stepover move taken there would cut a slot into whatever surrounds the area; a pocket steps
/// over at depth instead, because its walls bound the move and the material it travels through is
/// already cut. A round pocket enters on a helix — a ramp rather than a straight plunge, which is what
/// a small end mill survives — and then widens with full circles until it reaches the wall.
/// </para>
/// </remarks>
public sealed class MillingProgramGenerator : IMillingProgramGenerator
{
    /// <summary>Digits kept when a value is written out; Grbl resolves finer than this.</summary>
    private const string NumberFormat = "0.###";

    /// <summary>Slack for the accumulations in the pass and level lists, in millimetres.</summary>
    private const double Tolerance = 1e-9;

    /// <inheritdoc />
    public MillingProgram Generate(MillingOperation operation, MillingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        return operation switch
        {
            MillingOperation.Face => Face(parameters),
            MillingOperation.RectangularPocket => RectangularPocket(parameters),
            MillingOperation.CircularPocket => CircularPocket(parameters),

            // An operation this build does not know: refuse rather than cut something nobody asked for.
            _ => MillingProgram.Invalid(MillingError.InvalidDimensions),
        };
    }

    /// <summary>
    /// Face a rectangular area: sweep X over the whole area, step over in Y, once per depth level.
    /// </summary>
    /// <remarks>
    /// The tool centre runs half a diameter past every edge, so the cut reaches the area's boundary;
    /// between passes the tool lifts to the safe height and comes back down, which keeps the stepover
    /// from cutting a slot in whatever the operator's stock extends into.
    /// </remarks>
    private static MillingProgram Face(MillingParameters p)
    {
        if (!IsCuttable(p, p.Width, p.Height))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        double radius = p.ToolRadius;
        double xFrom = -radius;
        double xTo = p.Width + radius;
        IReadOnlyList<double> passes = Steps(-radius, p.Height + radius, p.StepOver);
        IReadOnlyList<double> levels = Levels(p.Depth, p.StepDown);

        var lines = new List<string>();
        WriteHeader(lines, p, $"face {N(p.Width)}x{N(p.Height)}");

        foreach (double z in levels)
        {
            for (int pass = 0; pass < passes.Count; pass++)
            {
                // Zig-zag: alternate the end the pass starts from, so the return rapid is short.
                double start = pass % 2 == 0 ? xFrom : xTo;
                double end = pass % 2 == 0 ? xTo : xFrom;

                lines.Add($"G0 Z{N(p.SafeZ)}");
                lines.Add($"G0 X{N(start)} Y{N(passes[pass])}");
                lines.Add($"G1 Z{N(-z)} F{N(p.PlungeFeedRate)}");
                lines.Add($"G1 X{N(end)} F{N(p.FeedRate)}");
            }
        }

        WriteFooter(lines, p);
        return MillingProgram.Valid(lines, levels.Count, p.Depth);
    }

    /// <summary>
    /// Clear a rectangular pocket to depth: the same raster as facing, kept half a diameter inside the
    /// walls, stepping over at depth and alternating direction.
    /// </summary>
    /// <remarks>
    /// The corners are left at the tool's radius — a raster clears the middle, not a square corner —
    /// which the wizard's own note says rather than dressing them with a contour pass.
    /// </remarks>
    private static MillingProgram RectangularPocket(MillingParameters p)
    {
        if (!IsCuttable(p, p.Width, p.Height))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        // The tool's centre has to stay half a diameter inside every wall, so a pocket that is not
        // wider than the tool cannot be cleared at all.
        if (p.Width <= p.ToolDiameter || p.Height <= p.ToolDiameter)
            return MillingProgram.Invalid(MillingError.ToolDoesNotFit);

        double radius = p.ToolRadius;
        double xFrom = radius;
        double xTo = p.Width - radius;
        IReadOnlyList<double> passes = Steps(radius, p.Height - radius, p.StepOver);
        IReadOnlyList<double> levels = Levels(p.Depth, p.StepDown);

        var lines = new List<string>();
        WriteHeader(lines, p, $"pocket {N(p.Width)}x{N(p.Height)}");

        foreach (double z in levels)
        {
            lines.Add($"G0 Z{N(p.SafeZ)}");
            lines.Add($"G0 X{N(xFrom)} Y{N(passes[0])}");
            lines.Add($"G1 Z{N(-z)} F{N(p.PlungeFeedRate)}");

            for (int pass = 0; pass < passes.Count; pass++)
            {
                // The feed of the level's first cut has to be stated: the plunge above set a slow one,
                // and every move after it would otherwise be made at the plunge feed.
                lines.Add($"G1 X{N(pass % 2 == 0 ? xTo : xFrom)}" +
                          (pass == 0 ? $" F{N(p.FeedRate)}" : string.Empty));

                if (pass + 1 < passes.Count)
                    lines.Add($"G1 Y{N(passes[pass + 1])}");
            }
        }

        WriteFooter(lines, p);
        return MillingProgram.Valid(lines, levels.Count, p.Depth);
    }

    /// <summary>
    /// Bore a round pocket (a hole) with an end mill: enter on a helix, then widen with full circles
    /// until the tool's centre reaches the wall, once per depth level.
    /// </summary>
    /// <remarks>
    /// The helix is the entry a small end mill wants: the tool ramps down one step per revolution
    /// instead of plunging, so the cut is spread along the edge. The first circle is never wider than
    /// the tool, which is what clears the centre as well as the ring.
    /// </remarks>
    private static MillingProgram CircularPocket(MillingParameters p)
    {
        if (!IsCuttable(p, p.Diameter))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        if (p.Diameter <= p.ToolDiameter)
            return MillingProgram.Invalid(MillingError.ToolDoesNotFit);

        // Where the tool's centre ends up at the wall, where it starts the helix (no wider than the
        // tool, so the cut covers the centre), and every circle in between.
        double wallRadius = p.Diameter / 2.0 - p.ToolRadius;
        double entryRadius = Math.Min(Math.Min(p.StepOver, p.ToolRadius), wallRadius);
        IReadOnlyList<double> widening = Steps(entryRadius, wallRadius, p.StepOver);
        IReadOnlyList<double> levels = Levels(p.Depth, p.StepDown);

        var lines = new List<string>();
        WriteHeader(lines, p, $"round pocket {N(p.Diameter)}");

        for (int level = 0; level < levels.Count; level++)
        {
            double depth = levels[level];

            // The height the previous level stopped at: inside the hole it is already cleared, so the
            // tool can feed straight down to it before ramping the next step away.
            double from = level == 0 ? 0 : levels[level - 1];

            lines.Add($"G0 Z{N(p.SafeZ)}");
            lines.Add($"G0 X{N(entryRadius)} Y0");
            lines.Add($"G1 Z{N(-from)} F{N(p.PlungeFeedRate)}");

            // Clockwise, which is climb milling on the inside of a hole with a right-hand cutter; the
            // full circle also descends, so the entry is a ramp and not a plunge.
            lines.Add($"G2 X{N(entryRadius)} Y0 Z{N(-depth)} I{N(-entryRadius)} J0 F{N(p.PlungeFeedRate)}");

            for (int circle = 1; circle < widening.Count; circle++)
            {
                lines.Add($"G1 X{N(widening[circle])} Y0 F{N(p.FeedRate)}");
                lines.Add($"G2 X{N(widening[circle])} Y0 I{N(-widening[circle])} J0");
            }
        }

        WriteFooter(lines, p);
        return MillingProgram.Valid(lines, levels.Count, p.Depth);
    }

    /// <summary>
    /// Whether the values the operator entered can be cut: the operation's own dimensions are positive
    /// (a zero would be a silent no-op) as are the tool, the depth, the steps and the feeds.
    /// </summary>
    private static bool IsCuttable(MillingParameters p, params double[] dimensions) =>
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
    /// The block every program opens with: the units and plane it works in, and the spindle if the
    /// operator asked for one.
    /// </summary>
    private static void WriteHeader(List<string> lines, MillingParameters p, string description)
    {
        lines.Add($"(Milling wizard: {description}, tool {N(p.ToolDiameter)}, depth {N(p.Depth)})");
        lines.Add("G21");
        lines.Add("G90");
        lines.Add("G17");

        if (p.SpindleRpm > 0)
            lines.Add($"M3 S{N(p.SpindleRpm)}");
    }

    /// <summary>
    /// The block every program ends with: clear the work, stop the spindle it started, end the program.
    /// </summary>
    private static void WriteFooter(List<string> lines, MillingParameters p)
    {
        lines.Add($"G0 Z{N(p.SafeZ)}");

        if (p.SpindleRpm > 0)
            lines.Add("M5");

        lines.Add("M30");
    }

    /// <summary>
    /// Positions from <paramref name="from"/> to <paramref name="to"/> no further apart than
    /// <paramref name="step"/>, with both ends included.
    /// </summary>
    /// <remarks>
    /// A step that does not divide the span evenly ends on <paramref name="to"/> rather than short of
    /// it, so the last pass always reaches the edge it was asked to cover.
    /// </remarks>
    private static IReadOnlyList<double> Steps(double from, double to, double step)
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
    private static IReadOnlyList<double> Levels(double depth, double stepDown)
    {
        var levels = new List<double>();

        for (double z = stepDown; z < depth - Tolerance; z += stepDown)
            levels.Add(Math.Round(z, 6));

        levels.Add(depth);
        return levels;
    }

    /// <summary>
    /// A value as it is written into the program: invariant, so the program never picks up the
    /// operator's decimal comma, and never "-0".
    /// </summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);
}
