namespace GrblPilot.Core.Communication;

/// <summary>
/// Current state of the controller link health monitor, exposed to UI ViewModels for displaying
/// disconnect warnings, reconnection progress, and NIC power-saving guidance.
/// </summary>
public sealed record ConnectionHealthSnapshot
{
    public static readonly ConnectionHealthSnapshot Normal = new();

    /// <summary>True when an unexpected disconnect banner should be shown to the operator.</summary>
    public bool HasAlert { get; init; }

    /// <summary>True when the disconnect happened while the machine or a job was active.</summary>
    public bool IsRunDisconnect { get; init; }

    /// <summary>True while an automatic reconnect attempt is in progress.</summary>
    public bool IsReconnecting { get; init; }

    /// <summary>True when repeated disconnects warrant Windows NIC / EEE power-saving guidance.</summary>
    public bool ShowPowerSavingGuidance { get; init; }

    /// <summary>Primary operator-facing status/warning message.</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>Optional guidance message (e.g. NIC power management / EEE check).</summary>
    public string GuidanceMessage { get; init; } = string.Empty;

    /// <summary>Number of unexpected disconnects recorded within the recent rolling window.</summary>
    public int RecentDisconnectCount { get; init; }

    /// <summary>True when a one-click manual reconnect is available.</summary>
    public bool CanReconnect { get; init; }
}

/// <summary>
/// Observes controller link health, manages safe recovery, and publishes UI-ready state snapshots.
/// </summary>
public interface IConnectionHealthMonitor
{
    /// <summary>Latest link health snapshot.</summary>
    ConnectionHealthSnapshot Current { get; }

    /// <summary>Raised whenever <see cref="Current"/> changes.</summary>
    event EventHandler<ConnectionHealthSnapshot>? StatusChanged;

    /// <summary>Manually triggers a reconnect attempt to the last connected endpoint.</summary>
    Task<bool> ReconnectNowAsync(CancellationToken ct = default);

    /// <summary>Dismisses the current alert banner (operator acknowledged).</summary>
    void DismissAlert();
}
