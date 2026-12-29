/*
 * PortableFileLog.cs - part of GrblPilot App (WPF)
 *
 * Writes IDiagnosticsService entries to rolling daily files under the app folder
 * (logs/grblpilot-yyyyMMdd.log) so post-mortem debugging works without touching
 * %APPDATA% or the registry (portable distribution rule).
 */

using System.Diagnostics;
using System.IO;
using System.Text;
using GrblPilot.Core.Diagnostics;

namespace GrblPilot.App.Services;

/// <summary>
/// Attaches a rolling, UTF-8 file sink next to the executable (<c>logs/</c>) to an
/// <see cref="IDiagnosticsService"/>.
/// </summary>
public sealed class PortableFileLog : IDisposable
{
    private const int RetentionDays = 14;
    private readonly IDiagnosticsService _diagnostics;
    private readonly string _directory;
    private readonly object _lock = new();
    private bool _disposed;

    private PortableFileLog(IDiagnosticsService diagnostics, string directory)
    {
        _diagnostics = diagnostics;
        _directory = directory;
        Directory.CreateDirectory(_directory);
        PruneOldFiles();

        // Flush any startup entries that were recorded before the sink attached.
        foreach (string existing in _diagnostics.GetEntries())
            AppendLine(existing);

        _diagnostics.EntryAdded += OnEntryAdded;
    }

    /// <summary>
    /// Attaches a portable file log under <c>&lt;AppBaseDirectory&gt;/logs</c> (or the supplied
    /// directory). Errors opening the log folder are traced without crashing startup.
    /// </summary>
    public static PortableFileLog? Attach(IDiagnosticsService diagnostics, string? directory = null)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);

        string target = directory ?? Path.Combine(AppContext.BaseDirectory, "logs");
        try
        {
            return new PortableFileLog(diagnostics, target);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"PortableFileLog: failed to initialize '{target}': {ex.Message}");
            return null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _diagnostics.EntryAdded -= OnEntryAdded;
    }

    private void OnEntryAdded(object? sender, string entry) => AppendLine(entry);

    private void AppendLine(string entry)
    {
        string path = Path.Combine(_directory, $"grblpilot-{DateTime.Now:yyyyMMdd}.log");
        lock (_lock)
        {
            try
            {
                File.AppendAllText(path, entry + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"PortableFileLog: write failed: {ex.Message}");
            }
        }
    }

    private void PruneOldFiles()
    {
        DateTime cutoff = DateTime.Now.Date.AddDays(-RetentionDays);
        foreach (string file in Directory.EnumerateFiles(_directory, "grblpilot-*.log"))
        {
            try
            {
                if (File.GetLastWriteTime(file) < cutoff)
                    File.Delete(file);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"PortableFileLog: prune failed for '{file}': {ex.Message}");
            }
        }
    }
}
