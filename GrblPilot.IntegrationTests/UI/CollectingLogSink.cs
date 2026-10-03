using System.Globalization;
using Avalonia.Logging;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// Captures Avalonia binding warnings/errors while it is installed as
/// <see cref="Logger.Sink"/>. Binding failures in a <c>DataTemplate</c> (item-typed paths)
/// cannot be caught by compiled bindings, so they are only visible at runtime.
/// </summary>
internal sealed class CollectingLogSink : ILogSink
{
    private readonly List<string> _bindingMessages = [];

    /// <summary>Messages logged at Warning or above in the binding area.</summary>
    public IReadOnlyList<string> BindingMessages => _bindingMessages;

    public bool IsEnabled(LogEventLevel level, string area) =>
        area == LogArea.Binding && level >= LogEventLevel.Warning;

    public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
        Record(level, area, messageTemplate, []);

    public void Log(
        LogEventLevel level,
        string area,
        object? source,
        string messageTemplate,
        params object?[] propertyValues) =>
        Record(level, area, messageTemplate, propertyValues);

    private void Record(LogEventLevel level, string area, string messageTemplate, object?[] values)
    {
        if (!IsEnabled(level, area))
            return;

        string message;
        try
        {
            message = values.Length == 0
                ? messageTemplate
                : string.Format(CultureInfo.InvariantCulture, messageTemplate, values);
        }
        catch (FormatException)
        {
            message = messageTemplate;
        }

        _bindingMessages.Add($"{level} {area}: {message}");
    }
}
