/*
 * MillingFeedPreset.cs - part of ioSender Core library
 *
 * One material's starting speeds for a six millimetre end mill.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// What an experienced mill hand would pencil at the top of a job card for one material.
/// </summary>
/// <remarks>
/// <para>
/// These are starting points, not rules. The table is written for a 6 mm end mill; the advisor scales it
/// to the tool actually in the spindle, and the operator can always take it slower. Nothing in Core
/// chooses a spindle speed for the machine — the console decides whether the program may turn the
/// spindle on at all (<see cref="MillingSpindleControl"/>).
/// </para>
/// <para>
/// The values are deliberately conservative (about 60–70% of a handbook): a first cut that is slower
/// than it could be is a cut the operator can repeat, while one that burns an edge teaches nothing.
/// </para>
/// </remarks>
public sealed record MillingFeedPreset
{
    /// <summary>The material this row is for.</summary>
    public required MillingMaterial Material { get; init; }

    /// <summary>Spindle speed to start from, in rpm.</summary>
    public required double SpindleRpm { get; init; }

    /// <summary>Cutting feed, in millimetres per minute.</summary>
    public required double FeedRate { get; init; }

    /// <summary>Feed used while entering the material, in millimetres per minute.</summary>
    public required double PlungeFeedRate { get; init; }

    /// <summary>How much to take off in one depth level, in millimetres.</summary>
    public required double StepDown { get; init; }

    /// <summary>Stepover between passes, as a percentage of the tool diameter.</summary>
    public required double StepOverPercent { get; init; }

    /// <summary>The tool diameter the row was written for, in millimetres.</summary>
    public double ToolDiameter { get; init; } = 6;
}
