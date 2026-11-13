/*
 * MillingTool.cs - part of ioSender Core library
 *
 * The cutter in the spindle: its kind, its diameter and how much of it can cut.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// A cutter the operator has put in the spindle.
/// </summary>
/// <remarks>
/// The flute length is the part that matters for safety, not the tool's overall length: a cutter can only
/// cut as deep as its flutes reach, and a program deeper than that rubs the shank against the work. The
/// wizard uses it to refuse a depth it cannot cut rather than leaving the operator to find out.
/// </remarks>
public sealed record MillingTool
{
    /// <summary>What kind of cutter it is.</summary>
    public required MillingToolKind Kind { get; init; }

    /// <summary>Diameter of the cutting part, in millimetres.</summary>
    public required double Diameter { get; init; }

    /// <summary>How much of the cutter can cut, in millimetres.</summary>
    public double FluteLength { get; init; } = 20;

    /// <summary>Radius of the cutter, in millimetres.</summary>
    public double Radius => Diameter / 2.0;

    /// <summary>Whether the tool has the numbers a program can be built from.</summary>
    public bool IsValid => Diameter > 0 && FluteLength > 0;
}
