using Microsoft.Extensions.Logging;

namespace GrblPilot.E2ETests.Support;

/// <summary>
/// Adapter that prefixes a category (e.g. <c>GrblPilot.Core.Diagnostics</c>) onto the lines
/// captured by <see cref="LogCapture"/>, so the app's diagnostics keep their origin.
/// </summary>
internal sealed class CaptureLogger : ILogger
{
    private readonly LogCapture _capture;
    private readonly string _category;

    public CaptureLogger(LogCapture capture, string category)
    {
        _capture = capture;
        _category = category;
    }

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        string message = formatter(state, exception);
        if (exception is not null)
            message += $" | {exception.GetType().Name}: {exception.Message}";

        _capture.Write($"app:{logLevel}:{_category}", message);
    }
}
