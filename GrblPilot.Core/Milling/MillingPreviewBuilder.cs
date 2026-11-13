/*
 * MillingPreviewBuilder.cs - part of ioSender Core library
 *
 * Draws what a milling operation does: the block from above with the toolpaths on it, the same block
 * from the front with the cut in it, and every level in between — the picture behind the milling
 * wizard's drawing.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// Builds the wizard's picture of a milling operation from the same parameters the program is built from.
/// </summary>
/// <remarks>
/// <para>
/// The step schedule is <see cref="MillingGeometry"/>'s, the same one the generator writes GCode with, so
/// the picture cannot promise a cut the program will not make. A step is one <b>depth level</b> (or one
/// peck): its toolpaths are what the tool travels in the plan during it, and its <see cref="MillingStage.Cut"/>
/// is what it took out of the block as seen from the front.
/// </para>
/// <para>
/// The front view is what makes the series a manual at all: in plan a pocket is the same raster at every
/// level, so the levels only differ by the depth they reach — which is exactly what that view shows.
/// </para>
/// </remarks>
public sealed class MillingPreviewBuilder : IMillingPreviewBuilder
{
    /// <summary>How finely a circle is drawn, in segments per turn.</summary>
    private const int CircleSteps = 48;

    /// <summary>The gap drawn between the block and whatever surrounds it, in millimetres.</summary>
    private const double WallMargin = 5.0;

    /// <inheritdoc />
    public MillingPreview Build(MillingOperation operation, MillingParameters parameters)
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

            _ => MillingPreview.Invalid(),
        };
    }

    /// <inheritdoc />
    public MillingPreview Build(MillingJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (!job.Stock.IsValid || job.Operations.Count == 0)
            return MillingPreview.Invalid();

        var stages = new List<MillingStage>();
        var features = new List<IReadOnlyList<MillingPoint>>();
        var dimensions = new List<MillingDimension>();

        double minX = double.PositiveInfinity;
        double minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity;
        double maxY = double.NegativeInfinity;
        double depth = 0;
        double toolDiameter = 0;

        foreach (MillingOperationSpec operation in job.Operations)
        {
            MillingPreview preview = Build(operation.Operation, operation.Parameters);

            if (!preview.IsValid)
                return MillingPreview.Invalid();

            // One block at the start, then every operation's levels in order: the stock is drawn once
            // and each operation adds its cuts on top of what the ones before it left.
            if (stages.Count == 0)
                stages.Add(preview.Stages[0]);

            stages.AddRange(preview.Stages.Skip(1));
            features.Add(preview.Feature);
            dimensions.AddRange(preview.Dimensions);

            minX = Math.Min(minX, preview.MinX);
            minY = Math.Min(minY, preview.MinY);
            maxX = Math.Max(maxX, preview.MaxX);
            maxY = Math.Max(maxY, preview.MaxY);
            depth = Math.Max(depth, preview.Depth);
            toolDiameter = operation.Tool.Diameter;
        }

        return new MillingPreview
        {
            MinX = minX,
            MinY = minY,
            MaxX = maxX,
            MaxY = maxY,
            Depth = depth,
            Feature = features[^1],
            Features = features,
            ToolDiameter = toolDiameter,
            Stages = stages,
            Dimensions = dimensions,
            IsValid = true,
        };
    }

    // ── Facing ──────────────────────────────────────────

    /// <summary>Every facing level sweeps the whole area, so the plan shows the same raster at each depth.</summary>
    private static MillingPreview Face(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.Width, p.Height))
            return MillingPreview.Invalid();

        double r = p.ToolRadius;
        IReadOnlyList<double> passes = MillingGeometry.Steps(-r, p.Height + r, p.StepOver);
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);
        var stages = new List<MillingStage> { Stock() };

        foreach (double level in levels)
        {
            var paths = new List<IReadOnlyList<MillingPoint>>();

            for (int pass = 0; pass < passes.Count; pass++)
            {
                double from = pass % 2 == 0 ? -r : p.Width + r;
                double to = pass % 2 == 0 ? p.Width + r : -r;

                paths.Add(Line(from, passes[pass], to, passes[pass]));
            }

            stages.Add(Level(level, levels[^1], MillingStageKind.Roughing, paths,
                [new MillingSpan(0, p.Width)], p.Depth));
        }

        double margin = Math.Max(r, WallMargin);
        return Preview(p, stages, Rect(0, 0, p.Width, p.Height),
        [
            Width(MillingField.Width, p.Width, 0, p.Width, station: -r),
            Height(MillingField.Height, p.Height, 0, p.Height, station: p.Width + r),
            DepthDimension(p.Depth, station: -r - margin),
        ], -r, -r, p.Width + r, p.Height + r);
    }

    // ── A rectangular pocket ────────────────────────────

    /// <summary>The same raster as facing, kept inside the walls, stepping over at depth.</summary>
    private static MillingPreview RectangularPocket(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.Width, p.Height))
            return MillingPreview.Invalid();

        if (p.Width <= p.ToolDiameter || p.Height <= p.ToolDiameter)
            return MillingPreview.Invalid();

        double r = p.ToolRadius;
        double xFrom = r;
        double xTo = p.Width - r;
        IReadOnlyList<double> passes = MillingGeometry.Steps(r, p.Height - r, p.StepOver);
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);
        var stages = new List<MillingStage> { Stock() };

        foreach (double level in levels)
        {
            // One polyline per level, because the passes join: the tool steps over at depth rather than
            // lifting, which is the whole difference between this and facing.
            var raster = new List<MillingPoint> { P(xFrom, passes[0]) };

            for (int pass = 0; pass < passes.Count; pass++)
            {
                raster.Add(P(pass % 2 == 0 ? xTo : xFrom, passes[pass]));

                if (pass + 1 < passes.Count)
                    raster.Add(P(pass % 2 == 0 ? xTo : xFrom, passes[pass + 1]));
            }

            stages.Add(Level(level, levels[^1], MillingStageKind.Roughing, [raster],
                [new MillingSpan(0, p.Width)], p.Depth));
        }

        double margin = Math.Max(r, WallMargin);
        return Preview(p, stages, Rect(0, 0, p.Width, p.Height),
        [
            Width(MillingField.Width, p.Width, 0, p.Width, station: -margin),
            Height(MillingField.Height, p.Height, 0, p.Height, station: p.Width + margin),
            DepthDimension(p.Depth, station: -margin),
        ], -margin, -margin, p.Width + margin, p.Height + margin);
    }

    // ── A round pocket ──────────────────────────────────

    /// <summary>Each level is a set of widening circles, the first no wider than the tool.</summary>
    private static MillingPreview CircularPocket(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.Diameter))
            return MillingPreview.Invalid();

        if (p.Diameter <= p.ToolDiameter)
            return MillingPreview.Invalid();

        double r = p.ToolRadius;
        double wall = p.Diameter / 2.0;
        double wallRadius = wall - r;
        double entryRadius = Math.Min(Math.Min(p.StepOver, r), wallRadius);
        IReadOnlyList<double> widening = MillingGeometry.Steps(entryRadius, wallRadius, p.StepOver);
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);
        var stages = new List<MillingStage> { Stock() };

        foreach (double level in levels)
        {
            var paths = widening.Select(radius => Circle(0, 0, radius)).ToList<IReadOnlyList<MillingPoint>>();

            stages.Add(Level(level, levels[^1], MillingStageKind.Roughing, paths,
                [new MillingSpan(-wall, wall)], p.Depth));
        }

        double margin = Math.Max(r, WallMargin);
        return Preview(p, stages, Circle(0, 0, wall),
        [
            new()
            {
                Value = p.Diameter,
                View = MillingView.Plan,
                Vertical = false,
                From = -wall,
                To = wall,
                Station = 0,
                Outward = false,
                Prefix = "Ø",
                Field = MillingField.Diameter,
            },
            DepthDimension(p.Depth, station: -wall - margin),
        ], -wall - margin, -wall - margin, wall + margin, wall + margin);
    }

    // ── A slot ──────────────────────────────────────────

    /// <summary>A slot is one plunge and one straight feed per level, as wide as the tool.</summary>
    private static MillingPreview Slot(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.SlotLength))
            return MillingPreview.Invalid();

        double r = p.ToolRadius;
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);
        var stages = new List<MillingStage> { Stock() };

        foreach (double level in levels)
        {
            stages.Add(Level(level, levels[^1], MillingStageKind.Slotting,
                [Line(0, 0, p.SlotLength, 0)], [new MillingSpan(0, p.SlotLength)], p.Depth));
        }

        double margin = Math.Max(r, WallMargin);
        return Preview(p, stages, Rect(0, -r, p.SlotLength, r),
        [
            Width(MillingField.SlotLength, p.SlotLength, 0, p.SlotLength, station: -r - margin),
            DepthDimension(p.Depth, station: -margin),
        ], -margin, -r - margin, p.SlotLength + margin, r + margin);
    }

    // ── A contour ───────────────────────────────────────

    /// <summary>The tool runs round the part, a radius clear of it; the cut is what lies outside.</summary>
    private static MillingPreview Contour(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.Width, p.Height))
            return MillingPreview.Invalid();

        double r = p.ToolRadius;
        IReadOnlyList<double> levels = MillingGeometry.Levels(p.Depth, p.StepDown);
        var stages = new List<MillingStage> { Stock() };

        foreach (double level in levels)
        {
            stages.Add(Level(level, levels[^1], MillingStageKind.Contouring,
                [Rect(-r, -r, p.Width + r, p.Height + r)],
                [new MillingSpan(-r - WallMargin, 0), new MillingSpan(p.Width, p.Width + r + WallMargin)],
                p.Depth));
        }

        double margin = r + WallMargin;
        return Preview(p, stages, Rect(0, 0, p.Width, p.Height),
        [
            Width(MillingField.Width, p.Width, 0, p.Width, station: -margin),
            Height(MillingField.Height, p.Height, 0, p.Height, station: p.Width + margin),
            DepthDimension(p.Depth, station: -margin),
        ], -margin, -margin, p.Width + margin, p.Height + margin);
    }

    // ── A drilling ──────────────────────────────────────

    /// <summary>A peck leaves no toolpath in the plan — it is a hole, getting deeper.</summary>
    private static MillingPreview Drill(MillingParameters p)
    {
        if (!MillingGeometry.IsCuttable(p, p.PeckDepth))
            return MillingPreview.Invalid();

        double r = p.ToolRadius;
        IReadOnlyList<double> pecks = MillingGeometry.Levels(p.Depth, p.PeckDepth);
        var stages = new List<MillingStage> { Stock() };

        foreach (double peck in pecks)
        {
            stages.Add(Level(peck, pecks[^1], MillingStageKind.Drilling, [],
                [new MillingSpan(-r, r)], p.Depth));
        }

        double margin = Math.Max(r, WallMargin);
        return Preview(p, stages, Circle(0, 0, r),
            [DepthDimension(p.Depth, station: -r - margin)], -r - margin, -r - margin, r + margin, r + margin);
    }

    // ── The shape every picture is made of ──────────────

    /// <summary>The block as it is set up, before anything is cut.</summary>
    private static MillingStage Stock() => new() { Kind = MillingStageKind.Stock, Paths = [] };

    /// <summary>
    /// The picture a plan is drawn from: what every variant shares — the depth, the tool, the stages it was
    /// cut in — with the shape and the box the caller worked out for itself.
    /// </summary>
    private static MillingPreview Preview(MillingParameters p, IReadOnlyList<MillingStage> stages,
                                          IReadOnlyList<MillingPoint> feature,
                                          IReadOnlyList<MillingDimension> dimensions,
                                          double minX, double minY, double maxX, double maxY) => new()
    {
        MinX = minX,
        MinY = minY,
        MaxX = maxX,
        MaxY = maxY,
        Depth = p.Depth,
        Feature = feature,
        ToolDiameter = p.ToolDiameter,
        Stages = stages.Select(stage => stage.Kind == MillingStageKind.Stock
            ? stage
            : stage with { ToolDiameter = p.ToolDiameter }).ToList(),
        Dimensions = dimensions,
        IsValid = true,
    };

    /// <summary>
    /// One depth level: where the tool goes, what the level takes out of the front view, and the tool's
    /// resting place at the end of it. The last level is the finished work, which the page says.
    /// </summary>
    private static MillingStage Level(double level, double last, MillingStageKind kind,
        IReadOnlyList<IReadOnlyList<MillingPoint>> paths, IReadOnlyList<MillingSpan> cut, double depth) => new()
    {
        Kind = level >= last - MillingGeometry.Tolerance ? MillingStageKind.Finishing : kind,
        Paths = paths,
        Cut = cut,
        Tool = paths.Count > 0 && paths[^1].Count > 0 ? paths[^1][^1] : new MillingPoint(0, 0),
        Depth = depth,
    };

    // ── The dimensions ──────────────────────────────────

    private static MillingDimension Width(MillingField field, double value, double from, double to, double station) => new()
    {
        Value = value,
        View = MillingView.Plan,
        Vertical = false,
        From = from,
        To = to,
        Station = station,
        Field = field,
    };

    private static MillingDimension Height(MillingField field, double value, double from, double to, double station) => new()
    {
        Value = value,
        View = MillingView.Plan,
        Vertical = true,
        From = from,
        To = to,
        Station = station,
        Field = field,
    };

    /// <summary>The depth, measured down the front view from the top of the stock.</summary>
    private static MillingDimension DepthDimension(double depth, double station) => new()
    {
        Value = depth,
        View = MillingView.Elevation,
        Vertical = true,
        From = 0,
        To = -depth,
        Station = station,
        Field = MillingField.Depth,
    };

    private static MillingPoint P(double x, double y) => new(x, y);

    private static IReadOnlyList<MillingPoint> Line(double x0, double y0, double x1, double y1) =>
        [P(x0, y0), P(x1, y1)];

    /// <summary>A closed rectangle.</summary>
    private static IReadOnlyList<MillingPoint> Rect(double x0, double y0, double x1, double y1) =>
        [P(x0, y0), P(x1, y0), P(x1, y1), P(x0, y1), P(x0, y0)];

    /// <summary>A closed circle, sampled finely enough to read as one.</summary>
    private static IReadOnlyList<MillingPoint> Circle(double cx, double cy, double radius)
    {
        var points = new List<MillingPoint>(CircleSteps + 1);

        for (int step = 0; step <= CircleSteps; step++)
        {
            double angle = 2.0 * Math.PI * step / CircleSteps;
            points.Add(P(cx + radius * Math.Cos(angle), cy + radius * Math.Sin(angle)));
        }

        return points;
    }
}
