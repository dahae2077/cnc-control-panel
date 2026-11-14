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
/// adjustment path is the settings file (<c>Milling:Feeds</c>, read by the head that owns the file), then
/// the console's "slower / faster" buttons, not a source change.
/// </para>
/// <para>
/// The tables are immutable and hold no machine state; the app registers one as
/// <see cref="IMillingLibrary"/> so a test can substitute another. <see cref="Shipped"/> is the table
/// the settings file is read over — a row the file leaves out keeps its shipped numbers.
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

    /// <summary>
    /// The rows shipped with the application, by material: the table a settings file is read over.
    /// </summary>
    public static IReadOnlyList<MillingFeedPreset> Shipped => Table;

    private readonly IReadOnlyList<MillingFeedPreset> _presets;

    /// <summary>The shipped table.</summary>
    public MillingLibrary()
        : this(Table)
    {
    }

    /// <summary>
    /// A table of the caller's own — the shipped rows with whatever the settings file changed.
    /// </summary>
    /// <param name="presets">One row per material, each with the numbers a cut starts from.</param>
    public MillingLibrary(IEnumerable<MillingFeedPreset> presets)
    {
        ArgumentNullException.ThrowIfNull(presets);

        _presets = presets.ToArray();

        if (_presets.Count == 0)
            throw new ArgumentException("The milling library needs at least one feed row.", nameof(presets));
    }

    /// <inheritdoc />
    public IReadOnlyList<MillingFeedPreset> Presets => _presets;

    /// <inheritdoc />
    public IReadOnlyList<MillingTool> Tools => ToolTable;

    /// <inheritdoc />
    public MillingFeedPreset For(MillingMaterial material)
    {
        foreach (MillingFeedPreset preset in _presets)
        {
            if (preset.Material == material)
                return preset;
        }

        throw new ArgumentOutOfRangeException(nameof(material), material,
            "The milling library has no feed preset for this material.");
    }
}
