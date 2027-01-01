/*
 * DebugAutoConnect.cs - part of ioSender App (WPF)
 *
 * Debug-only convenience: attach to GrblPilot.Simulator and load the test fixture.
 * Values come from appsettings.json (Simulator section) instead of being hard coded.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Net.Sockets;
using System.Windows;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.GCode.Data;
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

        int delayMs = simulator.GetValue("StartupDelayMs", 2000);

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
                diagnostics.LogWarning($"[DEBUG] Auto-connect failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Attempts to connect to the configured simulator (if reachable) and returns true when a link
    /// was established; otherwise injects debug sample data and returns false.
    /// </summary>
    public static async Task<bool> RunAsync(
        IConfiguration config,
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics)
    {
        var simulator = config.GetSection("Simulator");
        if (!simulator.GetValue("Enabled", false) || !simulator.GetValue("AutoConnect", false))
            return false;

        string host = simulator.GetValue("Host", "localhost");
        int port = simulator.GetValue("Port", 2324);
        string fixture = simulator.GetValue("AutoLoadFile", "test_gcode.nc");

        // Probe off the UI thread first so an absent simulator does not transition the open
        // connection dialog through Connecting -> Disconnected or stall for a full connect timeout.
        bool isListening = await IsTcpEndpointListeningAsync(host, port, TimeSpan.FromMilliseconds(250));

        if (Application.Current is null)
            return false;

        // ViewModel state must be mutated on the UI thread. The lambda is cast to Func<Task<bool>>
        // so the InvokeAsync overload that keeps the result is chosen: the Action overload
        // would silently drop the task and with it any connect failure.
        Task<bool> connected = await Application.Current.Dispatcher.InvokeAsync(
            (Func<Task<bool>>)(() => ConnectAndLoadAsync(mainVm, services, diagnostics, host, port, fixture, isListening)));

        return await connected;
    }

    private static async Task<bool> IsTcpEndpointListeningAsync(string host, int port, TimeSpan timeout)
    {
        try
        {
            using var client = new TcpClient();
            using var cts = new CancellationTokenSource(timeout);
            await client.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
            return client.Connected;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> ConnectAndLoadAsync(
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics,
        string host,
        int port,
        string fixture,
        bool isListening)
    {
        var connection = mainVm.Connection;
        var comms = services.GetRequiredService<ICommunicationService>();

        // Do not tear down an active connection or race with an in-progress attempt.
        if (connection.IsConnected || connection.IsConnecting || comms.ActiveStream?.IsOpen == true)
        {
            diagnostics.LogTrace("[DEBUG] Already connected or connecting; skipping simulator auto-connect.");
            return connection.IsConnected || comms.ActiveStream?.IsOpen == true;
        }

        if (!isListening)
        {
            diagnostics.LogWarning("[DEBUG] GrblPilot.Simulator is not listening; injecting debug sample data.");
            await InjectDebugSampleDataAsync(mainVm, services, diagnostics);
            return false;
        }

        string endpoint = $"{host}:{port}";
        diagnostics.LogTrace($"[DEBUG] Auto-connecting to {endpoint}...");

        await comms.ConnectAsync(StreamType.Tcp, endpoint, CancellationToken.None);

        // IsConnected follows the service's own Connected/Disconnected events (the view model
        // subscribes to them), so nothing has to be copied across here.
        if (comms.ActiveStream?.IsOpen != true)
        {
            if (connection.IsConnected)
            {
                diagnostics.LogTrace("[DEBUG] Already connected; skipping debug sample data injection.");
                return true;
            }

            diagnostics.LogWarning("[DEBUG] GrblPilot.Simulator is not listening; injecting debug sample data.");
            await InjectDebugSampleDataAsync(mainVm, services, diagnostics);
            return false;
        }

        connection.StreamType = StreamType.Tcp;
        connection.ConnectionString = endpoint;

        var controller = services.GetRequiredService<IControllerProtocol>();
        await controller.StatusReportAsync(CancellationToken.None);

        if (string.IsNullOrWhiteSpace(fixture))
            return true;

        string path = Path.IsPathRooted(fixture)
            ? fixture
            : Path.Combine(AppContext.BaseDirectory, fixture);

        if (!File.Exists(path))
        {
            diagnostics.LogWarning($"[DEBUG] Fixture not found: {path} (Simulator:AutoLoadFile)");
            return true;
        }

        await mainVm.Job.LoadFileCommand.ExecuteAsync(path);

        // Counted from the runner, not the view model: the view model takes TotalLines from a
        // notification it posts to the UI thread, so it still read 0 here and the log said the
        // fixture was empty when it had in fact loaded (measured — 0 lines logged, the listing
        // full of the program).
        diagnostics.LogTrace(
            $"[DEBUG] GCode loaded: {services.GetRequiredService<IJobRunner>().TotalLines} lines");
        return true;
    }

    private static async Task InjectDebugSampleDataAsync(
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics)
    {
        mainVm.Status.ReportedAxes = "XYZABC";

        var sampleState = new ControllerState
        {
            State = ControllerStatus.Idle,
            IsMachinePosition = false,
            WorkPosition = new Point6D
            {
                X = -1234.123,
                Y = 1234.123,
                Z = -1024.125,
                A = -259.987,
                B = 259.987,
                C = 180.5
            },
            MachinePosition = new Point6D
            {
                X = 1234.123,
                Y = -1234.123,
                Z = 1024.125,
                A = 259.987,
                B = -259.987,
                C = -180.5
            }
        };

        mainVm.Status.Dro.ApplyReport(sampleState);

        string samplePath = Path.Combine(AppContext.BaseDirectory, "sample_debug_1000.nc");
        if (File.Exists(samplePath))
        {
            await mainVm.Job.LoadFileCommand.ExecuteAsync(samplePath);
            diagnostics.LogTrace(
                $"[DEBUG] Sample data injected (XYZABC ±4-digit/±259.987°) + GCode loaded: {services.GetRequiredService<IJobRunner>().TotalLines} lines");
        }
        else
        {
            diagnostics.LogWarning($"[DEBUG] Sample GCode not found: {samplePath}");
        }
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

    /// <summary>No-op in Release builds.</summary>
    public static Task<bool> RunAsync(
        IConfiguration config,
        MainViewModel mainVm,
        IServiceProvider services,
        IDiagnosticsService diagnostics) => Task.FromResult(false);
#endif
}
