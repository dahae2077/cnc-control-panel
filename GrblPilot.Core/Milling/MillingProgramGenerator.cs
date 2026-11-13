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
/// (the corner of the area, the centre of a round pocket or a hole, the near end of a slot) and Z0 is
/// the top of the stock; every cutting move is therefore at a negative Z.
/// </para>
/// <para>
/// The paths are the ones an operator would follow by hand. Facing and a rectangular pocket are a
/// raster: facing lifts between passes, because the tool runs half its diameter past the area's edge and
/// a stepover move taken there would cut a slot into whatever surrounds the area; a pocket steps over at
/// depth instead, because its walls bound the move and the material it travels through is already cut. A
/// round pocket enters on a helix — a ramp rather than a straight plunge, which is what a small end mill
/// survives — and then widens with full circles until it reaches the wall. A slot is a plunge at the
/// zero and a feed its length; a contour runs round the outside of the part, where the tool's centre
/// keeps a radius clear of every wall; and a drilling pecks, coming back out to clear its chips, because
/// not every build takes a canned cycle.
/// </para>
/// <para>
/// The pass and level schedules live in <see cref="MillingGeometry"/>, shared with the wizard's preview
/// so the picture and the program agree.
/// </para>
/// </remarks>
public sealed class MillingProgramGenerator : IMillingProgramGenerator
{
    /// <summary>Digits kept when a value is written out; Grbl resolves finer than this.</summary>
    private const string NumberFormat = "0.###";

    /// <inheritdoc />
    public MillingProgram Generate(MillingOperation operation, MillingParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);

        return operation switch
        {
            MillingOperation.Face => Face(parameters),
            MillingOperation.RectangularPocket => RectangularPocket(parameters),
            MillingOperation.CircularPocket => CircularPocket(parameters),
            MillingOperation.Slot => Slot(parameters),
            MillingOperation.Contour => Contour(parameters),
            MillingOperation.Drill => Drill(parameters),

            // An operation this build does not know: refuse rather than cut something nobody asked for.
            _ => MillingProgram.Invalid(MillingError.InvalidDimensions),
        };
    }

    /// <inheritdoc />
    public MillingProgram Generate(MillingJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (!job.Stock.IsValid || job.Operations.Count == 0)
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        var lines = new List<string>
        {
            $"(Milling job: {job.Operations.Count} operations, stock " +
            $"{N(job.Stock.Width)}x{N(job.Stock.Height)}x{N(job.Stock.Thickness)})",
        };

        int passes = 0;
        int toolChanges = 0;
        double depth = 0;
        MillingTool? previous = null;

        foreach (MillingOperationSpec spec in job.Operations)
        {
            if (!spec.IsConsistent || !spec.Tool.IsValid)
                return MillingProgram.Invalid(MillingError.InvalidDimensions);

            // A manual spindle means the operator starts it: the job's policy wins over any rpm the
            // advice left in the parameters, so a multi-operation program never emits M3/M5 by itself.
            MillingParameters parameters = job.SpindleControl == MillingSpindleControl.Manual
                ? spec.Parameters with { SpindleRpm = 0 }
                : spec.Parameters;

            MillingProgram operation = Generate(spec.Operation, parameters);

            if (!operation.IsValid)
                return operation;

            if (previous is not null && !SameTool(previous, spec.Tool))
            {
                lines.Add($"M0 (tool change: {N(previous.Diameter)} -> {N(spec.Tool.Diameter)})");
                toolChanges++;
            }

            // Each operation carries its own units, plane and spindle start; only the end-of-program
            // M30 is dropped, so the blocks run one after another in the same program.
            int end = operation.Lines.Count;

            if (end > 0 && operation.Lines[end - 1] == "M30")
                end--;

            for (int i = 0; i < end; i++)
                lines.Add(operation.Lines[i]);

            passes += operation.Passes;
            depth = Math.Max(depth, operation.Depth);
            previous = spec.Tool;
        }

        lines.Add("M30");
        return MillingProgram.Valid(lines, passes, depth, job.Operations.Count, toolChanges);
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
        if (!MillingGeometry.IsCuttable(p, p.Width, p.Height))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        double radius = p.ToolRadius;
        double xFrom = -radius;
        double xTo = p.Width + radius;
        IReadOnlyList<double> passes = MillingGeometry.Steps(-radius, p.Height + radius, p.StepOver);
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);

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
        if (!MillingGeometry.IsCuttable(p, p.Width, p.Height))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        // The tool's centre has to stay half a diameter inside every wall, so a pocket that is not
        // wider than the tool cannot be cleared at all.
        if (p.Width <= p.ToolDiameter || p.Height <= p.ToolDiameter)
            return MillingProgram.Invalid(MillingError.ToolDoesNotFit);

        double radius = p.ToolRadius;
        double xFrom = radius;
        double xTo = p.Width - radius;
        IReadOnlyList<double> passes = MillingGeometry.Steps(radius, p.Height - radius, p.StepOver);
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);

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
        if (!MillingGeometry.IsCuttable(p, p.Diameter))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        if (p.Diameter <= p.ToolDiameter)
            return MillingProgram.Invalid(MillingError.ToolDoesNotFit);

        // Where the tool's centre ends up at the wall, where it starts the helix (no wider than the
        // tool, so the cut covers the centre), and every circle in between.
        double wallRadius = p.Diameter / 2.0 - p.ToolRadius;
        double entryRadius = Math.Min(Math.Min(p.StepOver, p.ToolRadius), wallRadius);
        IReadOnlyList<double> widening = MillingGeometry.Steps(entryRadius, wallRadius, p.StepOver);
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);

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
    /// Cut a straight slot one tool width wide: a plunge at the zero, then a feed its length, once per
    /// depth level.
    /// </summary>
    /// <remarks>
    /// The width of the slot is the tool itself, which is how a slot is cut by hand — the slot is as
    /// wide as the cutter and no wider, so the operator picks the cutter the slot is drawn with.
    /// </remarks>
    private static MillingProgram Slot(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.SlotLength))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);

        var lines = new List<string>();
        WriteHeader(lines, p, $"slot {N(p.SlotLength)} long");

        foreach (double z in levels)
        {
            lines.Add($"G0 Z{N(p.SafeZ)}");
            lines.Add("G0 X0 Y0");
            lines.Add($"G1 Z{N(-z)} F{N(p.PlungeFeedRate)}");
            lines.Add($"G1 X{N(p.SlotLength)} F{N(p.FeedRate)}");
        }

        WriteFooter(lines, p);
        return MillingProgram.Valid(lines, levels.Count, p.Depth);
    }

    /// <summary>
    /// Profile a rectangular part out of the stock: run the tool round its outside, once per depth
    /// level, the tool's centre a radius clear of every wall so the cut lands on the line.
    /// </summary>
    /// <remarks>
    /// The tool goes round counter-clockwise, which is the way a right-hand cutter climbs when it is
    /// cutting on its outside — the round pocket above goes the other way round for the same reason.
    /// </remarks>
    private static MillingProgram Contour(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.Width, p.Height))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        double radius = p.ToolRadius;
        double xFrom = -radius;
        double xTo = p.Width + radius;
        double yFrom = -radius;
        double yTo = p.Height + radius;
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);

        var lines = new List<string>();
        WriteHeader(lines, p, $"contour {N(p.Width)}x{N(p.Height)}");

        foreach (double z in levels)
        {
            lines.Add($"G0 Z{N(p.SafeZ)}");
            lines.Add($"G0 X{N(xFrom)} Y{N(yFrom)}");
            lines.Add($"G1 Z{N(-z)} F{N(p.PlungeFeedRate)}");
            lines.Add($"G1 X{N(xTo)} Y{N(yFrom)} F{N(p.FeedRate)}");
            lines.Add($"G1 X{N(xTo)} Y{N(yTo)}");
            lines.Add($"G1 X{N(xFrom)} Y{N(yTo)}");
            lines.Add($"G1 X{N(xFrom)} Y{N(yFrom)}");
        }

        WriteFooter(lines, p);
        return MillingProgram.Valid(lines, levels.Count, p.Depth);
    }

    /// <summary>
    /// Peck drill a hole the size of the tool at the zero: down a peck at a time, back out to the safe
    /// height between them so the chips clear.
    /// </summary>
    /// <remarks>
    /// The cycle is written out long-hand rather than handed to the controller: a canned drilling cycle
    /// is not in every Grbl build, and a program that quietly did nothing on the controller it was sent
    /// to would be worse than a longer listing. The spindle turns one way for the whole program, which
    /// is what a drill needs.
    /// </remarks>
    private static MillingProgram Drill(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.PeckDepth))
            return MillingProgram.Invalid(MillingError.InvalidDimensions);

        IReadOnlyList<double> pecks = MillingGeometry.Levels(p.Depth, p.PeckDepth);

        var lines = new List<string>();
        WriteHeader(lines, p, $"drill Ø{N(p.ToolDiameter)} deep {N(p.Depth)}");
        lines.Add($"G0 Z{N(p.SafeZ)}");
        lines.Add("G0 X0 Y0");

        double previous = 0;

        foreach (double depth in pecks)
        {
            // Back into the hole it has already made, then cut the next peck, then out to clear the
            // chips before the next one.
            lines.Add($"G0 Z{N(-previous)}");
            lines.Add($"G1 Z{N(-depth)} F{N(p.PlungeFeedRate)}");
            lines.Add($"G0 Z{N(p.SafeZ)}");

            previous = depth;
        }

        WriteFooter(lines, p);
        return MillingProgram.Valid(lines, pecks.Count, p.Depth);
    }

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
    /// A value as it is written into the program: invariant, so the program never picks up the
    /// operator's decimal comma, and never "-0".
    /// </summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);

    /// <summary>Whether two cutters are the same for the purpose of a tool-change stop.</summary>
    private static bool SameTool(MillingTool a, MillingTool b) =>
        a.Kind == b.Kind && Math.Abs(a.Diameter - b.Diameter) <= MillingGeometry.Tolerance;
}
