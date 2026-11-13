/*
 * MillingLibrary.cs - part of ioSender Core library
 *
 * The shipped speed table and the cutters the console offers first.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The wizard's shipped tables.
/// </summary>
/// <remarks>
/// <para>
/// The numbers are <em>provisional defaults</em> for a 6 mm end mill, about 60–70% of a handbook. They
/// are here to give a first-time operator a safe starting point, not to be right for every machine: the
/// adjustment path is the settings file (<c>Milling:Feeds</c>), then the console's "slower / faster"
/// buttons, not a source change.
/// </para>
/// <para>
/// The tables are immutable and hold no machine state; the app registers one as
/// <see cref="IMillingLibrary"/> so a test can substitute another.
/// </para>
/// </remarks>
public sealed class MillingLibrary : IMillingLibrary
{
    private static readonly MillingFeedPreset[] Table =
    [
        new()
        {
            Material = MillingMaterial.Aluminium,
            SpindleRpm = 8000,
            FeedRate = 300,
            PlungeFeedRate = 100,
            StepDown = 0.5,
            StepOverPercent = 45,
        },
        new()
        {
            Material = MillingMaterial.Wood,
            SpindleRpm = 12000,
            FeedRate = 800,
            PlungeFeedRate = 250,
            StepDown = 1.5,
            StepOverPercent = 50,
        },
        new()
        {
            Material = MillingMaterial.Mdf,
            SpindleRpm = 12000,
            FeedRate = 700,
            PlungeFeedRate = 200,
            StepDown = 1.0,
            StepOverPercent = 45,
        },
        new()
        {
            Material = MillingMaterial.Acrylic,
            SpindleRpm = 10000,
            FeedRate = 500,
            PlungeFeedRate = 150,
            StepDown = 0.8,
            StepOverPercent = 40,
        },
        new()
        {
            Material = MillingMaterial.Brass,
            SpindleRpm = 6000,
            FeedRate = 200,
            PlungeFeedRate = 80,
            StepDown = 0.3,
            StepOverPercent = 40,
        },
    ];

    private static readonly MillingTool[] ToolTable =
    [
        new() { Kind = MillingToolKind.EndMill, Diameter = 6 },
        new() { Kind = MillingToolKind.EndMill, Diameter = 4 },
        new() { Kind = MillingToolKind.EndMill, Diameter = 8 },
        new() { Kind = MillingToolKind.VBit, Diameter = 6 },
        new() { Kind = MillingToolKind.Drill, Diameter = 6, FluteLength = 30 },
    ];

    /// <inheritdoc />
    public IReadOnlyList<MillingFeedPreset> Presets => Table;

    /// <inheritdoc />
    public IReadOnlyList<MillingTool> Tools => ToolTable;

    /// <inheritdoc />
    public MillingFeedPreset For(MillingMaterial material)
    {
        foreach (MillingFeedPreset preset in Table)
        {
            if (preset.Material == material)
                return preset;
        }

        throw new ArgumentOutOfRangeException(nameof(material), material,
            "The milling library has no feed preset for this material.");
    }
}
