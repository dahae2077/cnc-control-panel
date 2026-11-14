/*
 * MillingFeeds.cs - part of ioSender App (WPF)
 *
 * The recommendation's speed table, read from the settings file (Milling:Feeds) over the shipped rows.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;
using Microsoft.Extensions.Configuration;

namespace GrblPilot.App.Services;

/// <summary>
/// Reads the milling speed table out of appsettings.
/// </summary>
/// <remarks>
/// <para>
/// The shipped rows (<see cref="MillingLibrary.Shipped"/>) are the start, and a row in the file changes
/// the numbers of its material. A row the file leaves out keeps its shipped numbers, so a settings file
/// that names only the material the operator cuts cannot leave the screen without a recommendation for
/// the other four. A number that is missing, not a number, or not above zero keeps the shipped value —
/// a typo in the file must not produce a cut that cannot be made.
/// </para>
/// <para>
/// The reading lives in the head because Core is pure .NET and the UI layer does not carry a
/// configuration dependency; the head is the one place that owns the settings file.
/// </para>
/// </remarks>
internal static class MillingFeeds
{
    /// <summary>The settings section the table is read from.</summary>
    internal const string Section = "Milling:Feeds";

    /// <summary>
    /// The table to register: the shipped rows, each overlaid with its row in the settings file.
    /// </summary>
    /// <param name="configuration">The host's configuration, already read from appsettings.</param>
    public static IReadOnlyList<MillingFeedPreset> Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var table = new List<MillingFeedPreset>(MillingLibrary.Shipped);

        foreach (IConfigurationSection row in configuration.GetSection(Section).GetChildren())
        {
            if (!Enum.TryParse(row["Material"], ignoreCase: true, out MillingMaterial material))
                continue;

            int at = table.FindIndex(preset => preset.Material == material);

            // The screen offers these materials; a name it does not know cannot be chosen, so there is
            // no row to put the numbers in and the entry is passed over rather than guessed at.
            if (at < 0)
                continue;

            table[at] = Overlay(table[at], row);
        }

        return table;
    }

    /// <summary>One row's numbers over another's: each field the file gives stays, the rest do not move.</summary>
    private static MillingFeedPreset Overlay(MillingFeedPreset basis, IConfigurationSection row) => basis with
    {
        SpindleRpm = Number(row, "SpindleRpm", basis.SpindleRpm),
        FeedRate = Number(row, "FeedRate", basis.FeedRate),
        PlungeFeedRate = Number(row, "PlungeFeedRate", basis.PlungeFeedRate),
        StepDown = Number(row, "StepDown", basis.StepDown),
        StepOverPercent = Math.Min(100, Number(row, "StepOverPercent", basis.StepOverPercent)),
        ToolDiameter = Number(row, "ToolDiameter", basis.ToolDiameter),
    };

    /// <summary>A number above zero, or the basis's own — a row cannot ask for a cut that does not exist.</summary>
    private static double Number(IConfigurationSection row, string name, double fallback) =>
        row.GetValue<double?>(name) is double value && value > 0 ? value : fallback;
}
