/*
 * DebugAutoConnect.cs - part of ioSender App (WPF)
 *
 * Debug-only convenience: attach to GrblPilot.Simulator and load the test fixture.
 * Values come from appsettings.json (Simulator section) instead of being hard coded.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Shell;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.App.Services;

/// <summary>
/// Development helper that connects to a running GrblPilot.Simulator a few seconds after startup and loads
/// a GCode fixture, so the UI can be exercised without a real controller. Configured through the
/// <c>Simulator</c> section of appsettings.json.
/// </summary>
internal static class DebugAutoConnect
{
#if DEBUG
    /// <summary>
    /// Schedules the auto-connect when <c>Simulator:Enabled</c> and <c>Simulator:AutoConnect</c> are
    /// both true. Never throws.
    /// </summary>
    public static void Schedule(
        IConfiguration config,
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics)
    {
        var simulator = config.GetSection("Simulator");
        if (!simulator.GetValue("Enabled", false) || !simulator.GetValue("AutoConnect", false))
            return;

        string host = simulator.GetValue("Host", "localhost");
        int port = simulator.GetValue("Port", 2324);
        string fixture = simulator.GetValue("AutoLoadFile", "test_gcode.nc");
        int delayMs = simulator.GetValue("StartupDelayMs", 2000);

        _ = Task.Run(async () =>
        {
            if (delayMs > 0)
                await Task.Delay(delayMs);

            try
            {
                // ViewModel state must be mutated on the UI thread. The lambda is cast to Func<Task>
                // so the InvokeAsync overload that keeps the result is chosen: the Action overload
                // would silently drop the task and with it any connect failure.
                Task connected = await Application.Current.Dispatcher.InvokeAsync(
                    (Func<Task>)(() => ConnectAndLoadAsync(mainVm, services, diagnostics, host, port, fixture)));

                await connected;
            }
            catch (Exception ex)
            {
                diagnostics.LogWarning($"[DEBUG] Auto-connect failed: {ex.Message}");
            }
        });
    }

    private static async Task ConnectAndLoadAsync(
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics,
        string host,
        int port,
        string fixture)
    {
        var connection = mainVm.Connection;
        var comms = services.GetRequiredService<ICommunicationService>();

        // Do not tear down an active connection (e.g. from UDP discovery or the startup dialog).
        if (connection.IsConnected || comms.ActiveStream?.IsOpen == true)
        {
            diagnostics.LogTrace("[DEBUG] Already connected; skipping simulator auto-connect.");
            return;
        }

        string endpoint = $"{host}:{port}";
        diagnostics.LogTrace($"[DEBUG] Auto-connecting to {endpoint}...");

        await comms.ConnectAsync(StreamType.Tcp, endpoint, CancellationToken.None);

        // IsConnected follows the service's own Connected/Disconnected events (the view model
        // subscribes to them), so nothing has to be copied across here.
        if (comms.ActiveStream?.IsOpen != true)
        {
            diagnostics.LogWarning("[DEBUG] GrblPilot.Simulator is not listening; skipping auto-connect.");
            return;
        }

        connection.StreamType = StreamType.Tcp;
        connection.ConnectionString = endpoint;

        var controller = services.GetRequiredService<IControllerProtocol>();
        await controller.StatusReportAsync(CancellationToken.None);

        if (string.IsNullOrWhiteSpace(fixture))
            return;

        string path = Path.IsPathRooted(fixture)
            ? fixture
            : Path.Combine(AppContext.BaseDirectory, fixture);

        if (!File.Exists(path))
        {
            diagnostics.LogWarning($"[DEBUG] Fixture not found: {path} (Simulator:AutoLoadFile)");
            return;
        }

        await mainVm.Job.LoadFileCommand.ExecuteAsync(path);

        // Counted from the runner, not the view model: the view model takes TotalLines from a
        // notification it posts to the UI thread, so it still read 0 here and the log said the
        // fixture was empty when it had in fact loaded (measured — 0 lines logged, the listing
        // full of the program).
        diagnostics.LogTrace(
            $"[DEBUG] GCode loaded: {services.GetRequiredService<IJobRunner>().TotalLines} lines");
    }
#else
    /// <summary>No-op in Release builds.</summary>
    public static void Schedule(
        IConfiguration config,
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics)
    {
    }
#endif
}
