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
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Avalonia.App.Services;
using GrblPilot.Avalonia.App.Views;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Services;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GrblPilot.Avalonia.App;

/// <summary>
/// Avalonia application entry point. Builds the Generic Host through the shared
/// composition root (<see cref="Extensions.ServiceCollectionExtensions"/>), then
/// shows the main window.
/// </summary>
public partial class App : Application
{
    private IHost? _host;
    private Task? _hostStartup;

    public override void Initialize()
    {
        // Themes/resources first so the styles declared in App.axaml keep precedence.
        AppThemes.Install(this);
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        RegisterExceptionHandlers();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            try
            {
                _host = BuildHost(desktop.Args ?? []);
                _hostStartup = StartHostAsync(_host);

                // Default language first: creating the ViewModels applies the user's
                // persisted selection (AppConfig), which must win over appsettings.
                ApplyConfiguredCulture();
                ShowMainWindow(desktop);
                DebugAutoConnect.Schedule(
                    _host.Services.GetRequiredService<IConfiguration>(),
                    _host.Services.GetRequiredService<MainViewModel>(),
                    _host.Services,
                    _host.Services.GetRequiredService<IDiagnosticsService>());

                desktop.Exit += OnDesktopExit;
            }
            catch (Exception ex)
            {
                ReportStartupFailure(ex);
                throw;
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    // ── Host lifecycle ─────────────────────────────────

    /// <summary>
    /// Composition root shared with the end-to-end tests, so both run against the
    /// exact same container.
    /// </summary>
    private static IHost BuildHost(string[] args) =>
        Host.CreateDefaultBuilder(args)
            .ConfigureServices((_, services) => services.AddGrblPilotAvaloniaApp())
            .ConfigureLogging(logging => logging.AddDebug())
            .Build();

    /// <summary>
    /// Applies the UI language from appsettings (<c>App:Locale</c>). Unknown values fall
    /// back to the default culture inside <see cref="LocalizationService"/>.
    /// </summary>
    private void ApplyConfiguredCulture()
    {
        var configuration = _host!.Services.GetRequiredService<IConfiguration>();
        var localization = _host.Services.GetRequiredService<ILocalizationService>();
        localization.Apply(configuration.GetValue("App:Locale", LocalizationService.DefaultCulture));
    }

    /// <summary>
    /// Starts the host without blocking the UI thread. A failing start is reported
    /// through <see cref="IDiagnosticsService"/> instead of being swallowed or
    /// deadlocking the dispatcher.
    /// </summary>
    private static async Task StartHostAsync(IHost host)
    {
        var diagnostics = host.Services.GetRequiredService<IDiagnosticsService>();
        try
        {
            await host.StartAsync();
            diagnostics.LogTrace("GrblPilot Avalonia App started.");
        }
        catch (Exception ex)
        {
            diagnostics.FatalError("Host start failed", ex,
                "Background services may not be running.");
        }
    }

    /// <summary>Wires the main window with its ViewModel and hands it to the lifetime.</summary>
    private void ShowMainWindow(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var mainWindow = _host!.Services.GetRequiredService<MainWindow>();
        mainWindow.DataContext = _host.Services.GetRequiredService<MainViewModel>();
        desktop.MainWindow = mainWindow;
    }

    /// <summary>
    /// Tears the host down. This is the last point at which the host can be disposed,
    /// so teardown is deliberately synchronous (the process exits right afterwards).
    /// </summary>
    private void OnDesktopExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        var diagnostics = _host?.Services.GetService<IDiagnosticsService>();
        diagnostics?.LogTrace("GrblPilot Avalonia App shutting down.");

        if (_host is null)
            return;

        try
        {
            _hostStartup?.GetAwaiter().GetResult();
            _host.StopAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            diagnostics?.LogWarning($"Shutdown failed: {ex.Message}");
        }
        finally
        {
            _host.Dispose();
        }
    }

    // ── Exception handlers (route to IDiagnosticsService) ─────────

    private void RegisterExceptionHandlers()
    {
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private void ReportStartupFailure(Exception ex)
    {
        var diagnostics = _host?.Services.GetService<IDiagnosticsService>();
        if (diagnostics is not null)
            diagnostics.FatalError("Startup failed", ex, "Application cannot start.");
        else
            System.Diagnostics.Trace.Fail($"Startup failed (no DI): {ex}");
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        var diagnostics = _host?.Services.GetService<IDiagnosticsService>();
        if (diagnostics is not null)
        {
            diagnostics.FatalError("AppDomain Unhandled Exception", ex,
                e.IsTerminating ? "Application will terminate." : "Non-terminal.");
        }
        else
        {
            System.Diagnostics.Trace.Fail($"Unhandled exception (no DI): {ex}");
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        var diagnostics = _host?.Services.GetService<IDiagnosticsService>();
        diagnostics?.FatalError("Unobserved Task Exception", e.Exception,
            "A task threw an exception that was never observed.");
        e.SetObserved();
    }
}
