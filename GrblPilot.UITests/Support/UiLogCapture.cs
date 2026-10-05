using Microsoft.Extensions.Logging;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Collects the application's diagnostics into memory so a failing scenario can dump them next to
/// the screenshot (the debug-bundle contract from docs/project-metadata: log.txt).
/// </summary>
public sealed class UiLogCapture : ILoggerProvider
{
    private readonly List<string> _lines = [];
    private readonly object _gate = new();

    /// <summary>Everything logged so far, oldest first.</summary>
    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (_gate)
                return [.. _lines];
        }
    }

    /// <summary>Appends a line written by the harness itself.</summary>
    public void Write(string message)
    {
        lock (_gate)
            _lines.Add(message);
    }

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private sealed class Logger(UiLogCapture owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                               Func<TState, Exception?, string> formatter)
        {
            string message = formatter(state, exception);
            owner.Write(exception is null
                ? $"{logLevel} {category}: {message}"
                : $"{logLevel} {category}: {message} :: {exception.GetType().Name}: {exception.Message}");
        }
    }
}
