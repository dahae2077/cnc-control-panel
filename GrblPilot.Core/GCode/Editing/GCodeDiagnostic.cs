/*
 * GCodeDiagnostic.cs - part of GrblPilot Core library
 *
 * One syntax or semantic problem found while validating a GCode document.
 */

namespace GrblPilot.Core.GCode.Editing;

/// <summary>Severity level of a GCode validation diagnostic.</summary>
public enum GCodeDiagnosticSeverity
{
    Warning,
    Error
}

/// <summary>
/// A single problem detected in a GCode document.
/// </summary>
/// <param name="Line">1-based line number in the document.</param>
/// <param name="StartColumn">0-based character offset within the line.</param>
/// <param name="Length">Length of the offending span (at least 1 when possible).</param>
/// <param name="Message">Plain-language Korean explanation for shop-floor operators.</param>
/// <param name="Severity">Error or warning.</param>
public readonly record struct GCodeDiagnostic(
    int Line,
    int StartColumn,
    int Length,
    string Message,
    GCodeDiagnosticSeverity Severity = GCodeDiagnosticSeverity.Error);
