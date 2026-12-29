/*
 * BindingTraceListener.cs - part of GrblPilot App (WPF)
 *
 * Routes WPF DataBinding trace warnings/errors into IDiagnosticsService so they
 * appear live in the Debug Window alongside unhandled exceptions and warnings.
 */

using System.Diagnostics;
using System.Text;
using GrblPilot.Core.Diagnostics;

namespace GrblPilot.App.Services;

/// <summary>
/// Captures WPF <see cref="PresentationTraceSources.DataBindingSource"/> output and
/// forwards warnings/errors to <see cref="IDiagnosticsService"/>.
/// </summary>
public sealed class BindingTraceListener : TraceListener
{
    private readonly Func<IDiagnosticsService?> _diagnosticsProvider;
    private readonly StringBuilder _lineBuffer = new();
    private readonly object _lock = new();

    [ThreadStatic]
    private static bool _inWrite;

    public BindingTraceListener(Func<IDiagnosticsService?> diagnosticsProvider)
    {
        _diagnosticsProvider = diagnosticsProvider ?? throw new ArgumentNullException(nameof(diagnosticsProvider));
    }

    /// <summary>Attach this listener to WPF's <c>DataBindingSource</c> at Warning level.</summary>
    public static void Install(Func<IDiagnosticsService?> diagnosticsProvider)
    {
        PresentationTraceSources.Refresh();
        var source = PresentationTraceSources.DataBindingSource;
        foreach (TraceListener existing in source.Listeners)
        {
            if (existing is BindingTraceListener)
                return;
        }

        source.Listeners.Add(new BindingTraceListener(diagnosticsProvider));
        source.Switch.Level = SourceLevels.Warning;
    }

    public override void Write(string? message)
    {
        if (string.IsNullOrEmpty(message))
            return;

        lock (_lock)
            _lineBuffer.Append(message);
    }

    public override void WriteLine(string? message)
    {
        if (_inWrite)
            return;

        string line;
        lock (_lock)
        {
            if (!string.IsNullOrEmpty(message))
                _lineBuffer.Append(message);

            line = _lineBuffer.ToString().Trim();
            _lineBuffer.Clear();
        }

        if (string.IsNullOrEmpty(line))
            return;

        _inWrite = true;
        try
        {
            _diagnosticsProvider()?.LogWarning($"[BIND] {line}");
        }
        finally
        {
            _inWrite = false;
        }
    }
}
