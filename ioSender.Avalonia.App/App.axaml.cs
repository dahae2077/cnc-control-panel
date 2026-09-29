/*
 * App.axaml.cs - part of ioSender App (Avalonia)
 *
 * Avalonia application entry point with Generic Host DI bootstrap.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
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

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ioSender.Avalonia.App.Services;
using ioSender.Avalonia.App.Views;
using ioSender.Core.Diagnostics;
using ioSender.Core.Extensions;
using ioSender.Infrastructure;
using ioSender.UI.Extensions;
using ioSender.UI.Services;
using ioSender.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ioSender.Avalonia.App;

/// <summary>
/// Avalonia application entry point. Builds the Generic Host, registers services,
/// and launches the MainWindow.
/// </summary>
public partial class App : Application
{
    private IHost _host = null!;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // ── Wire unhandled-exception handlers ────────────────
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                _host = Host.CreateDefaultBuilder(desktop.Args ?? [])
                    .ConfigureServices((ctx, services) =>
                    {
                        services.AddIoSenderCore();
                        services.AddIoSenderInfrastructure();
                        services.AddIoSenderUI();

                        // App-layer services
                        services.AddSingleton<IAppConfigService, AppConfigService>();
                        services.AddSingleton<IMessageBoxService, MessageBoxService>();
                        services.AddSingleton<IMacroEditorService, Services.MacroEditorService>();
                        services.AddSingleton<IWindowService, WindowService>();
                        services.AddSingleton<IThemeService, ThemeService>();
                        services.AddSingleton<IUrlService, UrlService>();

                        // Views
                        services.AddSingleton<MainWindow>();
                    })
                    .ConfigureLogging(logging =>
                    {
                        logging.AddDebug();
                    })
                    .Build();

                _host.StartAsync().GetAwaiter().GetResult();

                // Log startup for agent diagnosis
                var diag = _host.Services.GetRequiredService<IDiagnosticsService>();
                diag.LogTrace("ioSender Avalonia App started.");

                var mainWindow = _host.Services.GetRequiredService<MainWindow>();
                var mainVm = _host.Services.GetRequiredService<MainViewModel>();
                mainWindow.DataContext = mainVm;
                desktop.MainWindow = mainWindow;

#if DEBUG
                // ── Debug: auto-connect to GrblSimulator + load test GCode ──
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await Task.Delay(2000);

                        await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
                        {
                            try
                            {
                                var connVm = mainVm.Connection;
                                var jobVm = mainVm.Job;
                                var commSvc = _host.Services.GetRequiredService<ioSender.Infrastructure.ICommunicationService>();

                                // Configure and connect via service directly (avoid AsyncRelayCommand threading issue)
                                connVm.StreamType = ioSender.Core.Communication.StreamType.Tcp;
                                connVm.ConnectionString = "localhost:2324";

                                diag.LogTrace("[DEBUG] Auto-connecting to GrblSimulator...");
                                await commSvc.ConnectAsync(connVm.StreamType, connVm.ConnectionString, CancellationToken.None);

                                connVm.IsConnected = commSvc.ActiveStream?.IsOpen == true;
                                if (connVm.IsConnected)
                                {
                                    diag.LogTrace("[DEBUG] Connected to GrblSimulator.");

                                    // Request initial status report
                                    var grbl = _host.Services.GetRequiredService<ioSender.Core.Grbl.IGrblProtocol>();
                                    await grbl.StatusReportAsync(CancellationToken.None);
                                    diag.LogTrace("[DEBUG] Status report requested.");

                                    var gcodePath = System.IO.Path.GetFullPath(
                                        System.IO.Path.Combine(
                                            System.AppContext.BaseDirectory,
                                            "..", "..", "..", "..", "..", "test_gcode.nc"));

                                    if (System.IO.File.Exists(gcodePath))
                                    {
                                        diag.LogTrace($"[DEBUG] Loading test GCode: {gcodePath}");
                                        await jobVm.LoadFileCommand.ExecuteAsync(gcodePath);
                                        diag.LogTrace($"[DEBUG] GCode loaded: {jobVm.TotalLines} lines");
                                    }
                                }
                            }
                            catch (Exception ex)
                            {
                                diag.LogTrace($"[DEBUG] Auto-connect failed: {ex.Message}");
                            }
                        });
                    }
                    catch { }
                });
#endif

                desktop.Exit += async (s, e) =>
                {
                    var d = _host.Services.GetService<IDiagnosticsService>();
                    d?.LogTrace("ioSender Avalonia App shutting down.");

                    if (_host is not null)
                    {
                        await _host.StopAsync();
                        _host.Dispose();
                    }
                };
            }
            catch (Exception ex)
            {
                if (_host is not null)
                {
                    var diag = _host.Services.GetService<IDiagnosticsService>();
                    diag?.FatalError("Startup failed", ex, "Application cannot start.");
                }
                throw;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    // ── Exception handlers (route to IDiagnosticsService) ─────────

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        var diag = _host?.Services.GetService<IDiagnosticsService>();
        if (diag is not null)
        {
            diag.FatalError("AppDomain Unhandled Exception", ex,
                e.IsTerminating ? "Application will terminate." : "Non-terminal.");
        }
        else
        {
            System.Diagnostics.Trace.Fail($"Unhandled exception (no DI): {ex}");
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        var diag = _host?.Services.GetService<IDiagnosticsService>();
        diag?.FatalError("Unobserved Task Exception", e.Exception,
            "A task threw an exception that was never observed.");
        e.SetObserved();
    }
}
