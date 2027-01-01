/*
 * ControllerAutoConnect.cs - part of GrblPilot App (WPF)
 *
 * Automatically discovers GrblHAL Ethernet controllers via UDP broadcast and establishes
 * a connection when configured in appsettings.json (Discovery section).
 * Specification: agent/specs/udp_discovery_spec.md
 */

using System.Windows;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Shell;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.App.Services;

/// <summary>
/// Schedules UDP broadcast discovery at startup and connects to the first connectable GrblHAL
/// controller when <c>Discovery:Enabled</c> and <c>Discovery:AutoConnect</c> are both true.
/// </summary>
internal static class ControllerAutoConnect
{
    public static void Schedule(
        IConfiguration config,
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics)
    {
        var section = config.GetSection("Discovery");
        if (!section.GetValue("Enabled", false) || !section.GetValue("AutoConnect", false))
            return;

        int delayMs = section.GetValue("StartupDelayMs", 3000);

        _ = Task.Run(async () =>
        {
            if (delayMs > 0)
                await Task.Delay(delayMs);

            try
            {
                await RunAsync(config, mainVm, services, diagnostics);
            }
            catch (Exception ex)
            {
                diagnostics.LogWarning($"[Discovery] Auto-connect failed: {ex.Message}");
            }
        });
    }

    public static async Task<bool> RunAsync(
        IConfiguration config,
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics)
    {
        var section = config.GetSection("Discovery");
        if (!section.GetValue("Enabled", false) || !section.GetValue("AutoConnect", false))
            return false;

        int port = section.GetValue("Port", GrblHalDiscoveryProtocol.DefaultPort);
        int timeoutMs = section.GetValue("TimeoutMs", 2000);

        if (Application.Current is null)
            return false;

        Task<bool> connectTask = await Application.Current.Dispatcher.InvokeAsync(
            (Func<Task<bool>>)(() => DiscoverAndConnectAsync(
                mainVm, services, diagnostics, TimeSpan.FromMilliseconds(timeoutMs), port)));

        return await connectTask;
    }

    private static async Task<bool> DiscoverAndConnectAsync(
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics,
        TimeSpan timeout,
        int port)
    {
        var connection = mainVm.Connection;
        if (connection.IsConnected || connection.IsConnecting)
        {
            diagnostics.LogTrace("[Discovery] Already connected or connecting; skipping UDP auto-discovery.");
            return connection.IsConnected;
        }

        if (connection.IsDiscoveryPollingActive)
        {
            diagnostics.LogTrace("[Discovery] Connection dialog is already polling UDP discovery; skipping duplicate startup scan.");
            return false;
        }

        if (connection.IsManualConnectionExpanded)
        {
            diagnostics.LogTrace("[Discovery] Last successful connection was manual; skipping UDP auto-discovery.");
            return false;
        }

        diagnostics.LogTrace($"[Discovery] Scanning LAN for GrblHAL controllers (UDP :{port}, timeout {timeout.TotalMilliseconds:F0} ms)...");

        bool connected = await connection.TryAutoConnectDiscoveredAsync(timeout, port, CancellationToken.None);
        if (!connected)
        {
            diagnostics.LogTrace(
                $"[Discovery] No connectable GrblHAL controller auto-connected (found={connection.DiscoveredControllers.Count}, status='{connection.DiscoveryStatus}', lastError='{connection.LastError}', endpoint='{connection.StreamType} {connection.ConnectionString}').");
            return false;
        }

        diagnostics.LogTrace($"[Discovery] Auto-connected to {connection.StreamType} {connection.ConnectionString}");

        var controller = services.GetRequiredService<IControllerProtocol>();
        await controller.StatusReportAsync(CancellationToken.None);
        return true;
    }
}
