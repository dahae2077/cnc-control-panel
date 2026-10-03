/*
 * DebugAutoConnect.cs - part of ioSender App (Avalonia)
 *
 * Debug-only convenience: attach to GrblSimulator and load the test fixture.
 * Values come from appsettings.json (Simulator section) instead of being hard coded.
 *
 * v0.01 / 2026-10-02 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using Avalonia.Threading;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Grbl;
using GrblPilot.Infrastructure;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.Avalonia.App.Services;

/// <summary>
/// Development helper that connects to a running GrblSimulator a few seconds after
/// startup and loads a GCode fixture, so the UI can be exercised without a real
/// controller. Configured through the <c>Simulator</c> section of appsettings.json.
/// </summary>
internal static class DebugAutoConnect
{
#if DEBUG
    /// <summary>
    /// Schedules the auto-connect when <c>Simulator:Enabled</c> and
    /// <c>Simulator:AutoConnect</c> are both true. Never throws.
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
                // ViewModel state must be mutated on the UI thread.
                await Dispatcher.UIThread.InvokeAsync(
                    () => ConnectAndLoadAsync(mainVm, services, diagnostics, host, port, fixture));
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
        connection.StreamType = StreamType.Tcp;
        connection.ConnectionString = $"{host}:{port}";

        diagnostics.LogTrace($"[DEBUG] Auto-connecting to {connection.ConnectionString}...");

        var comms = services.GetRequiredService<ICommunicationService>();
        await comms.ConnectAsync(connection.StreamType, connection.ConnectionString, CancellationToken.None);
        connection.IsConnected = comms.ActiveStream?.IsOpen == true;

        if (!connection.IsConnected)
        {
            diagnostics.LogWarning("[DEBUG] GrblSimulator is not listening; skipping auto-connect.");
            return;
        }

        var grbl = services.GetRequiredService<IGrblProtocol>();
        await grbl.StatusReportAsync(CancellationToken.None);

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
        diagnostics.LogTrace($"[DEBUG] GCode loaded: {mainVm.Job.TotalLines} lines");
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
