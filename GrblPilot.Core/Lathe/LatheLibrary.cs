/*
 * LatheLibrary.cs - part of ioSender Core library
 *
 * The standard thread table and the material table the console fills numbers from.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Lathe;

/// <inheritdoc />
/// <remarks>
/// <para>
/// The threads are ISO metric coarse, plus the fine pitches a small lathe is actually asked for
/// (M10×1.25, M12×1.25, M16×1.5, M20×1.5). A bare size means the coarse thread; a size with a pitch
/// means that pitch when the table has it, and otherwise the coarse thread of that size — the console
/// says which one it took when it fills the step in.
/// </para>
/// <para>
/// The speeds are the starting points a turner would pencil on a job card: high-speed-steel tooling in
/// a rigid small lathe. They are deliberately conservative and deliberately not applied by themselves.
/// </para>
/// </remarks>
public sealed class LatheLibrary : ILatheLibrary
{
    private static readonly LatheThread[] ThreadTable =
    [
        new() { Name = "M3×0.5", Diameter = 3, Pitch = 0.5, IsCoarse = true },
        new() { Name = "M4×0.7", Diameter = 4, Pitch = 0.7, IsCoarse = true },
        new() { Name = "M5×0.8", Diameter = 5, Pitch = 0.8, IsCoarse = true },
        new() { Name = "M6×1", Diameter = 6, Pitch = 1, IsCoarse = true },
        new() { Name = "M8×1.25", Diameter = 8, Pitch = 1.25, IsCoarse = true },
        new() { Name = "M10×1.5", Diameter = 10, Pitch = 1.5, IsCoarse = true },
        new() { Name = "M12×1.75", Diameter = 12, Pitch = 1.75, IsCoarse = true },
        new() { Name = "M14×2", Diameter = 14, Pitch = 2, IsCoarse = true },
        new() { Name = "M16×2", Diameter = 16, Pitch = 2, IsCoarse = true },
        new() { Name = "M18×2.5", Diameter = 18, Pitch = 2.5, IsCoarse = true },
        new() { Name = "M20×2.5", Diameter = 20, Pitch = 2.5, IsCoarse = true },
        new() { Name = "M22×2.5", Diameter = 22, Pitch = 2.5, IsCoarse = true },
        new() { Name = "M24×3", Diameter = 24, Pitch = 3, IsCoarse = true },
        new() { Name = "M27×3", Diameter = 27, Pitch = 3, IsCoarse = true },
        new() { Name = "M30×3.5", Diameter = 30, Pitch = 3.5, IsCoarse = true },
        new() { Name = "M8×1", Diameter = 8, Pitch = 1 },
        new() { Name = "M10×1.25", Diameter = 10, Pitch = 1.25 },
        new() { Name = "M12×1.25", Diameter = 12, Pitch = 1.25 },
        new() { Name = "M14×1.5", Diameter = 14, Pitch = 1.5 },
        new() { Name = "M16×1.5", Diameter = 16, Pitch = 1.5 },
        new() { Name = "M18×1.5", Diameter = 18, Pitch = 1.5 },
        new() { Name = "M20×1.5", Diameter = 20, Pitch = 1.5 },
        new() { Name = "M24×2", Diameter = 24, Pitch = 2 },
    ];

    private static readonly LatheMaterialPreset[] MaterialTable =
    [
        new()
        {
            Name = "알루미늄", Aliases = ["AL", "알루", "AL6061", "AL7075"],
            SurfaceSpeed = 250, FeedRate = 200, PlungeFeedRate = 80, StepDown = 1.5,
        },
        new()
        {
            Name = "연강", Aliases = ["SS400", "SM45C", "철", "STEEL", "MILD"],
            SurfaceSpeed = 120, FeedRate = 150, PlungeFeedRate = 60, StepDown = 1.0,
        },
        new()
        {
            Name = "스테인리스", Aliases = ["SUS", "STS", "SUS304", "STAINLESS"],
            SurfaceSpeed = 80, FeedRate = 100, PlungeFeedRate = 40, StepDown = 0.6,
        },
        new()
        {
            Name = "황동", Aliases = ["BRASS", "BR", "동"],
            SurfaceSpeed = 200, FeedRate = 180, PlungeFeedRate = 70, StepDown = 1.2,
        },
        new()
        {
            Name = "플라스틱", Aliases = ["아크릴", "ACRYLIC", "POM", "PL"],
            SurfaceSpeed = 300, FeedRate = 250, PlungeFeedRate = 100, StepDown = 2.0,
        },
    ];

    /// <inheritdoc />
    public IReadOnlyList<LatheThread> Threads => ThreadTable;

    /// <inheritdoc />
    public IReadOnlyList<LatheMaterialPreset> Materials => MaterialTable;

    /// <inheritdoc />
    public LatheThread? FindThread(string text)
    {
        string key = Normalize(text);

        if (key.Length == 0)
            return null;

        LatheThread? named = ThreadTable.FirstOrDefault(thread => Normalize(thread.Name) == key);

        if (named is not null)
            return named;

        string size = key.StartsWith('M') ? key[1..] : key;
        string[] parts = size.Split('X', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length == 0 || !TryNumber(parts[0], out double diameter))
            return null;

        double? pitch = parts.Length > 1 && TryNumber(parts[1], out double said) ? said : null;

        LatheThread? exact = ThreadTable.FirstOrDefault(thread =>
            Same(thread.Diameter, diameter) && pitch is double wanted && Same(thread.Pitch, wanted));

        return exact ??
               ThreadTable.FirstOrDefault(thread => thread.IsCoarse && Same(thread.Diameter, diameter));
    }

    /// <inheritdoc />
    public LatheMaterialPreset? FindMaterial(string text) => Find(text);

    /// <summary>A word written without its spaces and in one case, so <c>m16x1.5</c> reads as <c>M16×1.5</c>.</summary>
    private static string Normalize(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        string key = text.Trim().ToUpperInvariant().Replace(" ", string.Empty);

        return key.Replace('×', 'X').Replace('*', 'X');
    }

    /// <summary>The table entry a material word names, by its name or one of its aliases.</summary>
    private static LatheMaterialPreset? Find(string text)
    {
        string key = text.Trim().ToUpperInvariant();

        if (key.Length == 0)
            return null;

        return MaterialTable.FirstOrDefault(preset =>
            preset.Name.ToUpperInvariant() == key ||
            preset.Aliases.Any(alias => alias.ToUpperInvariant() == key));
    }

    /// <summary>Two millimetre sizes are the same size.</summary>
    private static bool Same(double left, double right) => Math.Abs(left - right) < 0.0001;

    /// <summary>A number from a normalized key, in the invariant culture.</summary>
    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
}
