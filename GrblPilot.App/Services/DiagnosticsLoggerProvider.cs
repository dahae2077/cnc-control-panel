/*
 * DiagnosticsLoggerProvider.cs - part of GrblPilot App (WPF)
 *
 * Bridges Microsoft.Extensions.Logging (GrblPilot.*) into IDiagnosticsService so
 * warnings, errors and key infrastructure events (e.g. controller discovery) appear
 * live in the Debug Window and portable logs/.
 */

using GrblPilot.Core.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GrblPilot.App.Services;

/// <summary>
/// Forwards selected <see cref="ILogger"/> events into <see cref="IDiagnosticsService"/>.
/// A re-entrancy guard prevents loops when <see cref="DiagnosticsService"/> logs through its own
/// <see cref="ILogger{T}"/>.
/// </summary>
public sealed class DiagnosticsLoggerProvider : ILoggerProvider
{
    private readonly Func<IDiagnosticsService?> _diagnosticsProvider;

    [ThreadStatic]
    private static bool _inLog;

    public DiagnosticsLoggerProvider(Func<IDiagnosticsService?> diagnosticsProvider)
    {
        _diagnosticsProvider = diagnosticsProvider ?? throw new ArgumentNullException(nameof(diagnosticsProvider));
    }

    public ILogger CreateLogger(string categoryName) => new BridgeLogger(categoryName, _diagnosticsProvider);

    public void Dispose()
    {
    }

    private sealed class BridgeLogger(string category, Func<IDiagnosticsService?> provider) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (_inLog || !IsEnabled(logLevel))
                return;

            // Skip DiagnosticsService itself (it already writes directly to the buffer).
            if (category.EndsWith("DiagnosticsService", StringComparison.Ordinal))
                return;

            // Keep Information logs focused on our own app/discovery categories to avoid noise.
            if (logLevel == LogLevel.Information && !category.StartsWith("GrblPilot.", StringComparison.Ordinal))
                return;

            IDiagnosticsService? diagnostics = provider();
            if (diagnostics is null)
                return;

            string shortCategory = ShortCategory(category);
            string message = formatter(state, exception);
            string text = exception is null
                ? $"[{shortCategory}] {message}"
                : $"[{shortCategory}] {message} — {exception.GetType().Name}: {exception.Message}";

            _inLog = true;
            try
            {
                if (logLevel >= LogLevel.Warning)
                    diagnostics.LogWarning(text);
                else
                    diagnostics.LogTrace(text);
            }
            finally
            {
                _inLog = false;
            }
        }

        private static string ShortCategory(string fullName)
        {
            int dot = fullName.LastIndexOf('.');
            return dot >= 0 && dot < fullName.Length - 1 ? fullName[(dot + 1)..] : fullName;
        }
    }
}
