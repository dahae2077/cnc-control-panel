/*
 * IDiagnosticsService.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Diagnostics;

/// <summary>
/// Central diagnostics service for logging and error handling.
/// </summary>
public interface IDiagnosticsService
{
    event EventHandler<string>? EntryAdded;
    event EventHandler? CountsChanged;
    int WarningCount { get; }
    int ErrorCount { get; }
    void LogTrace(string message);
    void LogWarning(string message);
    void FatalError(string title, Exception? ex, string message);
    IReadOnlyList<string> GetEntries();
    void ClearEntries();
}
