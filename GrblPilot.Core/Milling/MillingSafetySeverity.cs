/*
 * MillingSafetySeverity.cs - part of ioSender Core library
 *
 * Whether a safety finding stops the job or only asks the operator to look.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// How hard a safety finding is.
/// </summary>
public enum MillingSafetySeverity
{
    /// <summary>Worth saying, but not a reason to refuse the move.</summary>
    Warning,

    /// <summary>The move or the start must not happen until it is fixed.</summary>
    Blocking,
}
