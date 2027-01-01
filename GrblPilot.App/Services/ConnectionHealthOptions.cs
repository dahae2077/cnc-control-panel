namespace GrblPilot.App.Services;

/// <summary>
/// Configuration bound from the <c>ConnectionHealth</c> section of <c>appsettings.json</c>.
/// </summary>
public sealed class ConnectionHealthOptions
{
    /// <summary>Seconds without any incoming controller traffic before declaring a Half-Open disconnect.</summary>
    public int TimeoutSeconds { get; set; } = 12;

    /// <summary>How often the watchdog checks for silence (milliseconds).</summary>
    public int CheckIntervalMs { get; set; } = 1000;

    /// <summary>If true, attempts bounded auto-reconnect when disconnected while Idle.</summary>
    public bool AutoReconnectOnIdle { get; set; } = true;

    /// <summary>Maximum number of automatic reconnect attempts after an Idle disconnect.</summary>
    public int MaxAutoReconnectAttempts { get; set; } = 3;

    /// <summary>Base delay in milliseconds between auto-reconnect attempts (doubles each attempt).</summary>
    public int ReconnectBaseDelayMs { get; set; } = 2000;

    /// <summary>Disconnect count within <see cref="RepeatedDisconnectWindowMinutes"/> that triggers NIC power-saving guidance.</summary>
    public int RepeatedDisconnectThreshold { get; set; } = 2;

    /// <summary>Rolling window (minutes) used to detect repeated disconnects.</summary>
    public int RepeatedDisconnectWindowMinutes { get; set; } = 30;
}
