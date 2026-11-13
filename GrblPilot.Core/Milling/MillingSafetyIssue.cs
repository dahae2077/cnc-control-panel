/*
 * MillingSafetyIssue.cs - part of ioSender Core library
 *
 * One thing that is wrong, what kind of fix it needs, and how far off it is.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// A safety finding: the gate, its severity, the fix, and the number the sentence needs.
/// </summary>
/// <remarks>
/// Core carries no sentences. The console builds them from the gate and the numbers, which keeps the
/// wording localised and lets a test assert on "X is 8 mm short" without matching Korean prose.
/// </remarks>
public sealed record MillingSafetyIssue
{
    /// <summary>Which check produced the finding.</summary>
    public required MillingSafetyGate Gate { get; init; }

    /// <summary>Whether it stops the move.</summary>
    public required MillingSafetySeverity Severity { get; init; }

    /// <summary>The kind of fix that clears it.</summary>
    public required MillingSafetyRemedy Remedy { get; init; }

    /// <summary>The axis it concerns — "X", "Y", "Z", several of them, or empty.</summary>
    public string Axis { get; init; } = string.Empty;

    /// <summary>How much the move misses by, in millimetres; zero when the finding has no size.</summary>
    public double AmountMm { get; init; }

    /// <summary>A finding that must be fixed before the move.</summary>
    public static MillingSafetyIssue Blocking(MillingSafetyGate gate, MillingSafetyRemedy remedy,
                                              string axis = "", double amount = 0) =>
        new()
        {
            Gate = gate,
            Severity = MillingSafetySeverity.Blocking,
            Remedy = remedy,
            Axis = axis,
            AmountMm = amount,
        };

    /// <summary>A finding worth saying, but not a reason to refuse the move.</summary>
    public static MillingSafetyIssue Warning(MillingSafetyGate gate, MillingSafetyRemedy remedy,
                                             string axis = "", double amount = 0) =>
        new()
        {
            Gate = gate,
            Severity = MillingSafetySeverity.Warning,
            Remedy = remedy,
            Axis = axis,
            AmountMm = amount,
        };
}
