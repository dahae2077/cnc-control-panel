/*
 * MillingSafetyReport.cs - part of ioSender Core library
 *
 * All the findings from one safety pass.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// What the safety checks found.
/// </summary>
/// <remarks>
/// Warnings are said and allowed; a blocking finding is what stops the start. Keeping both in one report
/// lets the console say "스핀들은 끄고 하세요" while still refusing to cut.
/// </remarks>
public sealed record MillingSafetyReport
{
    /// <summary>Everything found, in the order the checks ran.</summary>
    public required IReadOnlyList<MillingSafetyIssue> Issues { get; init; }

    /// <summary>The findings that stop the move or the start.</summary>
    public IReadOnlyList<MillingSafetyIssue> Blocking =>
        Issues.Where(issue => issue.Severity == MillingSafetySeverity.Blocking).ToList();

    /// <summary>Whether nothing blocks the move.</summary>
    public bool CanStart => Blocking.Count == 0;

    /// <summary>A report with nothing in it.</summary>
    public static MillingSafetyReport Empty { get; } = new() { Issues = [] };

    /// <summary>The first blocking finding, or null when there is none.</summary>
    public MillingSafetyIssue? FirstBlocking => Blocking.FirstOrDefault();
}
