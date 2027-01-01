namespace GrblPilot.Core.Communication;

/// <summary>
/// Read-only snapshot of the active Windows Ethernet adapter's power-saving and EEE state.
/// </summary>
public sealed record NicPowerStatus
{
    public bool IsSupported { get; init; }
    public string AdapterName { get; init; } = string.Empty;
    public bool? PowerSavingEnabled { get; init; }
    public bool? EeeEnabled { get; init; }
    public string Summary { get; init; } = string.Empty;
}

/// <summary>
/// Outcome of an opt-in elevated request to disable NIC power management and EEE.
/// </summary>
public sealed record NicPowerDisableResult
{
    public bool Success { get; init; }
    public bool CanceledByUser { get; init; }
    public string AdapterName { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

/// <summary>
/// Inspects and (only on explicit user action with UAC elevation) disables Windows NIC power
/// management and Energy-Efficient Ethernet (EEE) settings on the adapter reaching the controller.
/// </summary>
public interface INicPowerManagementService
{
    /// <summary>Reads the current NIC power-saving/EEE status without requiring admin rights.</summary>
    Task<NicPowerStatus> InspectAsync(string? targetHost, CancellationToken ct = default);

    /// <summary>
    /// Prompts for UAC elevation once and disables NIC power-saving and EEE properties on the
    /// adapter reaching <paramref name="targetHost"/>, then re-inspects the result.
    /// </summary>
    Task<NicPowerDisableResult> DisablePowerSavingAsync(string? targetHost, CancellationToken ct = default);
}
