namespace GrblPilot.UI.Features.Connection;

/// <summary>
/// Manages the lifecycle of the bundled C firmware simulator (<c>grblHAL_sim.exe</c>)
/// for console testing without physical hardware.
/// </summary>
public interface IFirmwareSimulatorRunner : IDisposable
{
    /// <summary>True when the bundled simulator executable exists on disk.</summary>
    bool IsAvailable { get; }

    /// <summary>True when a simulator process launched by this runner is currently alive.</summary>
    bool IsRunning { get; }

    /// <summary>Loopback TCP port of the running simulator, or 0 when stopped.</summary>
    int Port { get; }

    /// <summary>Starts the bundled simulator on a free loopback port and returns <c>"127.0.0.1:&lt;port&gt;"</c>.</summary>
    Task<string> StartAsync(CancellationToken ct = default);

    /// <summary>Stops the running simulator process if one is active.</summary>
    void Stop();
}
