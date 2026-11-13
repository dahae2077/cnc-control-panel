/*
 * MillingPreview.cs - part of ioSender Core library
 *
 * What the milling wizard draws: the block seen from above, the same block seen from the front with the
 * cut in it, and the steps between the two — the picture the operator judges before loading a program.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>A point in the plan, in millimetres — X across, Y along.</summary>
public readonly record struct MillingPoint(double X, double Y);

/// <summary>A stretch of the front view, in millimetres along X.</summary>
public readonly record struct MillingSpan(double From, double To);

/// <summary>Which view of the block a dimension is measured in.</summary>
public enum MillingView
{
    /// <summary>The plan (seen from above): X and Y.</summary>
    Plan,

    /// <summary>The elevation (seen from the front): X and the cutting depth.</summary>
    Elevation,
}

/// <summary>The parameters a drawn dimension stands for — what an input on that line edits.</summary>
/// <remarks>
/// The preview draws a dimension for every size the finished feature is judged by, and the page puts an
/// editable box on it: the operator changes the number where the drawing shows it. This is what ties the
/// two together, so neither has to guess from the order of the dimensions.
/// </remarks>
public enum MillingField
{
    /// <summary>Width of the area or part along X.</summary>
    Width,

    /// <summary>Height of the area or part along Y.</summary>
    Height,

    /// <summary>Diameter of the round pocket.</summary>
    Diameter,

    /// <summary>How long the slot runs along X.</summary>
    SlotLength,

    /// <summary>How deep the cut goes below the stock's top.</summary>
    Depth,
}

/// <summary>What one step of the cut is, so the page can name it in the operator's own language.</summary>
public enum MillingStageKind
{
    /// <summary>The block as it is set up, before anything is cut.</summary>
    Stock,

    /// <summary>A roughing level: material taken out, short of the finished depth.</summary>
    Roughing,

    /// <summary>The level that reaches the finished depth.</summary>
    Finishing,

    /// <summary>A slot cut to one level.</summary>
    Slotting,

    /// <summary>A level of profiling round the part.</summary>
    Contouring,

    /// <summary>One peck of a drilled hole.</summary>
    Drilling,
}

/// <summary>One step of the cut, the way a manual shows it.</summary>
/// <remarks>
/// The paths are what the tool travels in the plan during this step; <see cref="Cut"/> is what it has
/// taken out of the block as seen from the front, which is what makes one depth level look different
/// from the next — in plan a pocket is the same raster at every level.
/// </remarks>
public sealed record MillingStage
{
    /// <summary>What the step is.</summary>
    public required MillingStageKind Kind { get; init; }

    /// <summary>The toolpaths cut in this step, in the plan. One entry per pass.</summary>
    public required IReadOnlyList<IReadOnlyList<MillingPoint>> Paths { get; init; }

    /// <summary>The stretches of X this step has cut away, for the front view.</summary>
    public IReadOnlyList<MillingSpan> Cut { get; init; } = [];

    /// <summary>Where the tool stands at the end of the step, in the plan.</summary>
    public MillingPoint? Tool { get; init; }

    /// <summary>The depth this step cut to, in millimetres below the top.</summary>
    public double? Depth { get; init; }

    /// <summary>Diameter of the cutter that takes this step, in millimetres; zero for the stock.</summary>
    public double ToolDiameter { get; init; }
}

/// <summary>A dimension line's fact, the way a drawing carries it.</summary>
public sealed record MillingDimension
{
    /// <summary>The measurement, in millimetres.</summary>
    public required double Value { get; init; }

    /// <summary>Which view it is drawn in.</summary>
    public required MillingView View { get; init; }

    /// <summary>
    /// True when the line runs vertically — measuring Y in the plan, or the depth in the elevation —
    /// and false when it runs along X.
    /// </summary>
    public required bool Vertical { get; init; }

    /// <summary>The span's ends along the axis it measures: millimetres, or depths in the elevation.</summary>
    public required double From { get; init; }

    public required double To { get; init; }

    /// <summary>Where the line stands on the other axis.</summary>
    public required double Station { get; init; }

    /// <summary>
    /// True when the line stands clear of the block, so the view pushes it outwards; false when it is
    /// drawn across the feature it measures, the way a diameter is.
    /// </summary>
    public bool Outward { get; init; } = true;

    /// <summary>A short prefix shown with the value, "Ø" for a diameter and empty otherwise.</summary>
    public string Prefix { get; init; } = "";

    /// <summary>The parameter this dimension measures, or <c>null</c> when it is a read-out only.</summary>
    public MillingField? Field { get; init; }
}

/// <summary>
/// The picture of one milling operation: the block, the feature it is heading for, and the steps
/// between — plus the dimensions the finished work is measured by.
/// </summary>
/// <remarks>
/// Built by <see cref="IMillingPreviewBuilder"/> from the same parameters the program is built from, and
/// on the same pass and level schedule (<see cref="MillingGeometry"/>), so the picture and the program
/// agree. An operation that cannot be cut comes back invalid, exactly as the generator refuses it.
/// </remarks>
public sealed record MillingPreview
{
    /// <summary>The block's extent in the plan, in millimetres. X0 Y0 is the operator's own zero.</summary>
    public required double MinX { get; init; }

    public required double MinY { get; init; }

    public required double MaxX { get; init; }

    public required double MaxY { get; init; }

    /// <summary>How deep the finished cut goes below the top, for the front view.</summary>
    public required double Depth { get; init; }

    /// <summary>The finished feature's outline in the plan, closed — what the cut is aiming at.</summary>
    public required IReadOnlyList<MillingPoint> Feature { get; init; }

    /// <summary>The finished outline of every operation, in cutting order.</summary>
    public IReadOnlyList<IReadOnlyList<MillingPoint>> Features { get; init; } = [];

    /// <summary>The cutter's diameter, so the drawing can show the tool at its own size.</summary>
    public required double ToolDiameter { get; init; }

    /// <summary>The steps of the cut, in the order they are taken; the last one is the finished work.</summary>
    public required IReadOnlyList<MillingStage> Stages { get; init; }

    /// <summary>The dimensions the finished work is measured by, drawn as dimension lines.</summary>
    public IReadOnlyList<MillingDimension> Dimensions { get; init; } = [];

    /// <summary>Whether the parameters could be drawn (they could be cut).</summary>
    public bool IsValid { get; init; }

    /// <summary>The step the finished work is shown in — the last one, or 0 when there is none.</summary>
    public int LastStageIndex => Stages.Count > 0 ? Stages.Count - 1 : 0;

    /// <summary>A picture that could not be built — the parameters cannot be cut.</summary>
    public static MillingPreview Invalid() => new()
    {
        MinX = 0,
        MinY = 0,
        MaxX = 1,
        MaxY = 1,
        Depth = 1,
        Feature = [],
        ToolDiameter = 0,
        Stages = [],
    };
}
