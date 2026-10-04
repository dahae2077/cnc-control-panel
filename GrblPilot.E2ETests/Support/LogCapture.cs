using Avalonia.Controls;
using Avalonia.Logging;
using Microsoft.Extensions.Logging;

namespace GrblPilot.E2ETests.Support;

/// <summary>
/// One place that collects every log stream an end-to-end scenario produces, so a failure
/// can be diagnosed from a single file:
/// <list type="bullet">
///   <item>Avalonia framework logs (<see cref="ILogSink"/>) — warnings and above only, so
///   layout/rendering chatter cannot bury the interesting lines</item>
///   <item>application diagnostics (<see cref="ILoggerProvider"/>, i.e. <c>IDiagnosticsService</c>) at every level</item>
///   <item>the in-process controller simulator (<see cref="GrblSimulator.ILogger"/>)</item>
/// </list>
/// Consecutive identical messages are collapsed into one line with a repeat count, so a
/// repeatedly logged condition does not turn the artifact into megabytes.
/// </summary>
public sealed class LogCapture :
    ILogSink,
    ILoggerProvider,
    GrblSimulator.ILogger
{
    private readonly object _gate = new();
    private readonly List<string> _lines = new();

    private string? _pending;
    private int _pendingRepeats;

    /// <summary>Snapshot of everything captured so far, in arrival order.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_gate)
            {
                FlushPending();
                return _lines.ToArray();
            }
        }
    }

    /// <summary>Captured lines joined for a text artifact.</summary>
    public string Text
    {
        get
        {
            lock (_gate)
            {
                FlushPending();
                return string.Join(Environment.NewLine, _lines);
            }
        }
    }

    /// <summary>Appends a line (used by helper types and the harness itself).</summary>
    public void Write(string source, string message)
    {
        lock (_gate)
        {
            string entry = $"{source} {message}";

            if (entry == _pending)
            {
                _pendingRepeats++;
                return;
            }

            FlushPending();
            _pending = entry;
            _pendingRepeats = 1;
        }
    }

    /// <summary>True when any captured line contains <paramref name="fragment"/>.</summary>
    public bool Contains(string fragment)
    {
        lock (_gate)
        {
            FlushPending();
            return _lines.Exists(line => line.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Appends the pending entry (and its repeat count) to the list.</summary>
    private void FlushPending()
    {
        if (_pending is null)
            return;

        string suffix = _pendingRepeats > 1 ? $" (x{_pendingRepeats})" : string.Empty;
        _lines.Add($"[{DateTime.Now:HH:mm:ss.fff}] {_pending}{suffix}");
        _pending = null;
        _pendingRepeats = 0;
    }

    // ── Avalonia framework logs ─────────────────────────

    bool ILogSink.IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning;

    void ILogSink.Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
        Write($"av:{level}:{area}", $"{messageTemplate}{Describe(source)}");

    void ILogSink.Log(
        LogEventLevel level,
        string area,
        object? source,
        string messageTemplate,
        params object?[] propertyValues) =>
        Write($"av:{level}:{area}",
            $"{SafeFormat(messageTemplate, propertyValues)}{Describe(source)}");

    /// <summary>
    /// Where an Avalonia log entry came from, appended to its message: a binding failure carries the
    /// control and the expression that failed, and a line that only says "an error occurred" cannot
    /// be acted on. Avalonia logs the failing control as the source, so its name and data context
    /// say which binding it was.
    /// </summary>
    private static string Describe(object? source) => source switch
    {
        null => string.Empty,
        Control control =>
            $" [src={control.GetType().Name} name={control.Name ?? "-"}"
            + $" dc={control.DataContext?.GetType().Name ?? "null"}]",
        _ => $" [src={source.GetType().Name}]"
    };

    // ── Application diagnostics ─────────────────────────

    ILogger ILoggerProvider.CreateLogger(string categoryName) => new CaptureLogger(this, categoryName);

    void IDisposable.Dispose()
    {
        // The capture outlives the host: the harness reads it after stopping the host.
    }

    // ── Controller simulator ────────────────────────────

    void GrblSimulator.ILogger.Log(string message) => Write("sim:", message);

    private static string SafeFormat(string template, object?[] values)
    {
        try
        {
            return values.Length == 0
                ? template
                : string.Format(System.Globalization.CultureInfo.InvariantCulture, template, values);
        }
        catch (FormatException)
        {
            return template;
        }
    }
}
