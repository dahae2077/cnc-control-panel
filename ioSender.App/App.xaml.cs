/*
 * App.xaml.cs - part of ioSender App
 *
 * Generic Host bootstrap and DI composition root.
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

using System.Windows;
using System.Windows.Threading;
using ioSender.App.Services;
using ioSender.App.Views;
using ioSender.Core.Diagnostics;
using ioSender.Core.Extensions;
using ioSender.Infrastructure;
using ioSender.UI.Extensions;
using ioSender.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ioSender.App;

/// <summary>
/// Application entry point. Builds the Generic Host, registers services,
/// displays the MainWindow, and wires unhandled-exception handlers
/// so the agent can self-diagnose crashes.
/// </summary>
public partial class App : Application
{
    private IHost _host = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        // ── Wire unhandled-exception handlers early ────────────────
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        base.OnStartup(e);

        _host = Host.CreateDefaultBuilder(e.Args)
            .ConfigureServices((ctx, services) =>
            {
                services.AddIoSenderCore();
                services.AddIoSenderInfrastructure();
                services.AddIoSenderUI();

                // App-layer services
                services.AddSingleton<IMessageBoxService, MessageBoxService>();
                services.AddSingleton<IMacroEditorService, MacroEditorService>();
                services.AddSingleton<IAppConfigService, AppConfigService>();

                // Views
                services.AddSingleton<MainWindow>();
            })
            .ConfigureLogging(logging =>
            {
                logging.AddDebug();
                logging.AddEventLog();
            })
            .Build();

        await _host.StartAsync();

        // Log startup for agent diagnosis
        var diag = _host.Services.GetRequiredService<IDiagnosticsService>();
        diag.LogTrace("ioSender App started.");

        var mainWindow = _host.Services.GetRequiredService<MainWindow>();
        mainWindow.DataContext = _host.Services.GetRequiredService<MainViewModel>();
        mainWindow.Show();
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        var diag = _host.Services.GetService<IDiagnosticsService>();
        diag?.LogTrace("ioSender App shutting down.");

        await _host.StopAsync();
        _host.Dispose();
        base.OnExit(e);
    }

    // ── Exception handlers (route to IDiagnosticsService) ─────────

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        var diag = _host.Services.GetService<IDiagnosticsService>();
        if (diag is not null)
        {
            diag.FatalError("AppDomain Unhandled Exception", ex,
                e.IsTerminating ? "Application will terminate." : "Non-terminal.");
        }
        else
        {
            // Last resort: no DI available yet
            System.Diagnostics.Trace.Fail($"Unhandled exception (no DI): {ex}");
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        var diag = _host.Services.GetService<IDiagnosticsService>();
        diag?.FatalError("Dispatcher Unhandled Exception", e.Exception,
            "An unhandled exception occurred on the UI thread.");
        e.Handled = true; // prevent immediate crash; let the agent inspect
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        var diag = _host.Services.GetService<IDiagnosticsService>();
        diag?.FatalError("Unobserved Task Exception", e.Exception,
            "A task threw an exception that was never observed.");
        e.SetObserved();
    }
}
