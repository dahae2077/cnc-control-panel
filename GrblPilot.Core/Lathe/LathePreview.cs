/*
 * LathePreview.cs - part of ioSender Core library
 *
 * What the lathe wizard draws: the material, the finished part, and the steps between — the picture
 * the operator judges before loading a program.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Lathe;

/// <summary>
/// A point on a lathe profile seen from the side: how far along Z, and the diameter there.
/// </summary>
/// <remarks>
/// Diameters, not radii, so the numbers here are the numbers on the operator's drawing. Z runs
/// negative away from the free end of the bar, the same way the program works.
/// </remarks>
public readonly record struct LatheProfilePoint(double Z, double Diameter);

/// <summary>What one step of the cut is, so the page can name it in the operator's own language.</summary>
public enum LatheStageKind
{
    /// <summary>The bar as it is set up, before anything is cut.</summary>
    Stock,

    /// <summary>A facing pass: the end brought back by one step.</summary>
    Facing,

    /// <summary>A roughing pass: material taken down, short of the finished size.</summary>
    Roughing,

    /// <summary>The finishing pass, on the finished line.</summary>
    Finishing,

    /// <summary>A groove plunged into the work.</summary>
    Grooving,

    /// <summary>A groove taken to the centre: the work is parted off.</summary>
    Parting,

    /// <summary>A boring pass: the hole opened out by one step.</summary>
    Boring,

    /// <summary>A threading pass: the thread cut one pass deeper.</summary>
    Threading,
}

/// <summary>Where the tool stands during a step, in the section's own coordinates.</summary>
public sealed record LatheTool
{
    /// <summary>How far along Z the tool's tip is.</summary>
    public required double Z { get; init; }

    /// <summary>The diameter the tool's tip is at.</summary>
    public required double Diameter { get; init; }
}

/// <summary>
/// One step of the cut, the way a manual shows it: the material that is left, where the tool is, and
/// the numbers the page names it by.
/// </summary>
/// <remarks>
/// The profile is the boundary of the material in the upper half only — the section a turner reads a
/// drawing by — from the chuck end to the free end. The <see cref="Bore"/> is the hole it leaves, from
/// the free end back to its bottom, and empty when there is none. The view mirrors the half about the
/// axis to draw the bar.
/// </remarks>
public sealed record LathePreviewStage
{
    /// <summary>What the step is.</summary>
    public required LatheStageKind Kind { get; init; }

    /// <summary>The material left after the step, upper half, chuck end first.</summary>
    public required IReadOnlyList<LatheProfilePoint> Profile { get; init; }

    /// <summary>The bore this step opens, free end first, or empty when the step leaves the bar solid.</summary>
    public IReadOnlyList<LatheProfilePoint> Bore { get; init; } = [];

    /// <summary>Where the tool stands for this step, when it is in the picture.</summary>
    public LatheTool? Tool { get; init; }

    /// <summary>How many program passes the step stands for (1 for a single pass).</summary>
    public int Passes { get; init; } = 1;

    /// <summary>The diameter the step worked to, when the caption names one.</summary>
    public double? KeyDiameter { get; init; }

    /// <summary>The Z the step worked to, when the caption names one.</summary>
    public double? KeyZ { get; init; }
}

/// <summary>A dimension line's fact, drawn on the finished part (CAD style).</summary>
public sealed record LatheDimension
{
    /// <summary>The measurement, in millimetres.</summary>
    public required double Value { get; init; }

    /// <summary>True for a diameter (a vertical dimension across the axis), false for a length.</summary>
    public required bool Vertical { get; init; }

    /// <summary>Where the dimension sits along Z: the station for a diameter, the near end for a length.</summary>
    public double Z { get; init; }

    /// <summary>The far end along Z for a length; ignored for a diameter.</summary>
    public double To { get; init; }

    /// <summary>A short prefix shown with the value, "Ø" for a diameter and empty for a length.</summary>
    public string Prefix { get; init; } = "";

    /// <summary>
    /// The parameter this dimension measures, or <c>null</c> when it is a read-out only. The page puts
    /// an editable box on a dimension that names a field, so the operator changes the number where the
    /// drawing shows it.
    /// </summary>
    public LatheField? Field { get; init; }
}

/// <summary>
/// The picture of one lathe operation: the material it starts from, the part it finishes, and the
/// steps in between — plus the dimensions the finished part is measured by.
/// </summary>
/// <remarks>
/// Built by <see cref="ILathePreviewBuilder"/> from the same parameters the program is built from, so
/// the picture and the program agree. An operation that cannot be cut comes back invalid, exactly as
/// the generator refuses it, and the page then shows the reason rather than a picture of nothing.
/// </remarks>
public sealed record LathePreview
{
    /// <summary>Outside diameter of the bar as it is set up, in millimetres.</summary>
    public required double StockDiameter { get; init; }

    /// <summary>The chuck-side end of the drawn bar (the left of the picture).</summary>
    public required double ZBack { get; init; }

    /// <summary>The free end of the drawn bar (the right of the picture).</summary>
    public required double ZRight { get; init; }

    /// <summary>The finished outline, upper half, chuck end first — the size the cut aims at.</summary>
    public required IReadOnlyList<LatheProfilePoint> Finished { get; init; }

    /// <summary>The steps of the cut, in the order they are taken; the last one is the finished part.</summary>
    public required IReadOnlyList<LathePreviewStage> Stages { get; init; }

    /// <summary>The finished part's measurements, drawn as dimension lines.</summary>
    public IReadOnlyList<LatheDimension> Dimensions { get; init; } = [];

    /// <summary>Whether the parameters could be drawn (they could be cut).</summary>
    public bool IsValid { get; init; }

    /// <summary>The step the finished part is shown in — the last one, or 0 when there is none.</summary>
    public int LastStageIndex => Stages.Count > 0 ? Stages.Count - 1 : 0;

    /// <summary>A picture that could not be built — the parameters cannot be cut.</summary>
    public static LathePreview Invalid(double stockDiameter) => new()
    {
        StockDiameter = stockDiameter,
        ZBack = -1,
        ZRight = 0,
        Finished = [],
        Stages = [],
        IsValid = false,
    };
}
