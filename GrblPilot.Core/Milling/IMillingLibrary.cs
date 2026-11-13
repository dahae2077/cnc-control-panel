/*
 * IMillingLibrary.cs - part of ioSender Core library
 *
 * The tables the milling advisor reads: materials, their starting speeds, and the tools on offer.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The wizard's tables: the materials it can advise for and the cutters it offers.
/// </summary>
/// <remarks>
/// An interface rather than a static table so a test can hand the advisor a different row without
/// touching the shipped one, and so a future settings screen can replace the table without a rebuild.
/// </remarks>
public interface IMillingLibrary
{
    /// <summary>One row per material, in the order the console lists them.</summary>
    IReadOnlyList<MillingFeedPreset> Presets { get; }

    /// <summary>The cutters the console offers first, in the order it lists them.</summary>
    IReadOnlyList<MillingTool> Tools { get; }

    /// <summary>The starting speeds for a material.</summary>
    /// <param name="material">The material the operator named.</param>
    MillingFeedPreset For(MillingMaterial material);
}
