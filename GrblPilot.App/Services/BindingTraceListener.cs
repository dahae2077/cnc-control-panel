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
/// Captures WPF <see cref="PresentationTraceSources.DataBindingSource"/> and
/// <see cref="PresentationTraceSources.ResourceDictionarySource"/> output and forwards
/// warnings/errors to <see cref="IDiagnosticsService"/>.
/// </summary>
public sealed class BindingTraceListener : TraceListener
{
    private readonly Func<IDiagnosticsService?> _diagnosticsProvider;
    private readonly string _tag;
    private readonly StringBuilder _lineBuffer = new();
    private readonly object _lock = new();

    [ThreadStatic]
    private static bool _inWrite;

    public BindingTraceListener(Func<IDiagnosticsService?> diagnosticsProvider, string tag = "[BIND]")
    {
        _diagnosticsProvider = diagnosticsProvider ?? throw new ArgumentNullException(nameof(diagnosticsProvider));
        _tag = string.IsNullOrWhiteSpace(tag) ? "[BIND]" : tag;
    }

    /// <summary>
    /// Attach listeners to WPF's <c>DataBindingSource</c> and <c>ResourceDictionarySource</c>
    /// at Warning level.
    /// </summary>
    public static void Install(Func<IDiagnosticsService?> diagnosticsProvider)
    {
        PresentationTraceSources.Refresh();
        Attach(PresentationTraceSources.DataBindingSource, diagnosticsProvider, "[BIND]");
        Attach(PresentationTraceSources.ResourceDictionarySource, diagnosticsProvider, "[RES]");
    }

    private static void Attach(TraceSource source, Func<IDiagnosticsService?> diagnosticsProvider, string tag)
    {
        foreach (TraceListener existing in source.Listeners)
        {
            if (existing is BindingTraceListener listener && listener._tag == tag)
                return;
        }

        source.Listeners.Add(new BindingTraceListener(diagnosticsProvider, tag));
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
            _diagnosticsProvider()?.LogWarning($"{_tag} {line}");
        }
        finally
        {
            _inWrite = false;
        }
    }
}
