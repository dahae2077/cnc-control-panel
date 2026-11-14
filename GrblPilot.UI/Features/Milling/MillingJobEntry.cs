/*
 * MillingJobEntry.cs - part of ioSender UI library
 *
 * One row of the milling screen's operation list: which operation it is, what cuts it, how deep.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// One operation the job has been told to cut, as the list beside the job's picture shows it.
/// </summary>
/// <remarks>
/// The row carries its own place in the cutting order because that is what the remove button sends back:
/// the list is rebuilt whole on every change, so an index kept aside would go stale the moment an
/// operation above it is taken out.
/// </remarks>
public sealed record MillingJobEntry
{
    /// <summary>The row's place in the cutting order, from zero.</summary>
    public required int Index { get; init; }

    /// <summary>The number the operator counts the row by, from one.</summary>
    public int Number => Index + 1;

    /// <summary>What the operation is, with the cutter and the depth in one line.</summary>
    public required string Text { get; init; }

    /// <summary>The remove button's automation id, so a scenario presses the row it means.</summary>
    public string RemoveId => $"milling.job.remove.{Index}";
}
