/*
 * App.xaml.cs - part of ioSender App (WPF)
 *
 * WPF application entry point with Generic Host DI bootstrap.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Threading;
using GrblPilot.Core.Diagnostics;
using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Services;
using GrblPilot.UI.Shell;
using GrblPilot.App.Extensions;
using GrblPilot.App.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GrblPilot.App;

/// <summary>
/// WPF application entry point. Builds the Generic Host through the shared composition root
/// (<see cref="Extensions.ServiceCollectionExtensions"/>) and shows the main window.
/// </summary>
/// <remarks>
/// The UI tests (<c>GrblPilot.UITests</c>) build the same host and window themselves, so this class
/// only owns the process-level concerns: startup order, culture, and exception handling.
/// </remarks>
public partial class App : Application
{
    private IHost? _host;
    private Task? _hostStartup;
    private PortableFileLog? _fileLog;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterExceptionHandlers();

        try
        {
            // Resources first: the views are loaded while the window is created below.
            AppThemes.Install(this);

            _host = BuildHost(e.Args);
            ProductionServiceGuard.Verify(_host.Services);
            _fileLog = PortableFileLog.Attach(_host.Services.GetRequiredService<IDiagnosticsService>());
            BindingTraceListener.Install(Diagnostics);
            _hostStartup = StartHostAsync(_host);

            // Default language first: creating the ViewModels applies the user's persisted
            // selection (AppConfig), which must win over appsettings.
            ApplyConfiguredCulture();
            ShowMainWindow();
            MarkUpdateStartupVerified();
            ScheduleDebugAutoConnect();
            ScheduleControllerAutoConnect();
            ShowConnectionDialogOnStartup();
        }
        catch (Exception ex)
        {
            ReportStartupFailure(ex);
            throw;
        }
    }

    /// <summary>
    /// Writes <c>updates/startup.verified</c> once the main window is alive so
    /// <c>GrblPilot.Updater</c> knows the new release booted cleanly (otherwise it auto-rolls back).
    /// </summary>
    private void MarkUpdateStartupVerified()
    {
        if (_host is null)
            return;

        try
        {
            var store = _host.Services.GetService<Core.Updates.IUpdateBackupStore>();
            var version = _host.Services.GetService<Core.Updates.IUpdateVersionProvider>()?.CurrentVersion ?? "0.1.0";
            store?.MarkStartupVerified(version);
        }
        catch (Exception ex)
        {
            Diagnostics()?.LogWarning($"Failed to write update startup verification marker: {ex.Message}");
        }
    }

    /// <summary>
    /// Applies the UI language from appsettings (<c>App:Locale</c>). Unknown values fall back to the
    /// default culture inside <see cref="LocalizationService"/>.
    /// </summary>
    private void ApplyConfiguredCulture()
    {
        if (_host is null)
            return;

        var configuration = _host.Services.GetRequiredService<IConfiguration>();
        var localization = _host.Services.GetRequiredService<ILocalizationService>();
        localization.Apply(configuration.GetValue("App:Locale", LocalizationService.DefaultCulture));
    }

    /// <summary>
    /// Opens the connection settings dialog right after the main window has rendered so the
    /// operator can pick or confirm a controller connection on startup.
    /// </summary>
    private void ShowConnectionDialogOnStartup()
    {
        if (_host is null)
            return;

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_host is null)
                return;

            var mainVm = _host.Services.GetRequiredService<MainViewModel>();
            if (mainVm.Connection.IsConnected)
                return;

            var windows = _host.Services.GetRequiredService<IWindowService>();
            _ = windows.ShowDialogAsync(mainVm.Connection);
        });
    }

    /// <summary>
    /// Debug builds only: attaches to the simulator configured in appsettings (and loads the test
    /// fixture) so the UI can be exercised without a controller. No-op in Release builds.
    /// </summary>
    private void ScheduleDebugAutoConnect()
    {
        if (_host is null)
            return;

        DebugAutoConnect.Schedule(
            _host.Services.GetRequiredService<IConfiguration>(),
            _host.Services.GetRequiredService<MainViewModel>(),
            _host.Services,
            _host.Services.GetRequiredService<IDiagnosticsService>());
    }

    /// <summary>
    /// Schedules UDP broadcast discovery to auto-connect to a GrblHAL Ethernet controller when
    /// configured in appsettings (<c>Discovery</c> section).
    /// </summary>
    private void ScheduleControllerAutoConnect()
    {
        if (_host is null)
            return;

        ControllerAutoConnect.Schedule(
            _host.Services.GetRequiredService<IConfiguration>(),
            _host.Services.GetRequiredService<MainViewModel>(),
            _host.Services,
            _host.Services.GetRequiredService<IDiagnosticsService>());
    }

    /// <summary>
    /// Composition root shared with the UI tests, so both run against the exact same container.
    /// </summary>
    private IHost BuildHost(string[] args) =>
        Host.CreateDefaultBuilder(args)
            .ConfigureServices((_, services) => services.AddGrblPilotApp())
            .ConfigureLogging(logging =>
            {
                logging.AddDebug();
                logging.AddProvider(new DiagnosticsLoggerProvider(Diagnostics));
            })
            .Build();

    /// <summary>
    /// Starts the host without blocking the UI thread. A failing start is reported through
    /// <see cref="IDiagnosticsService"/> instead of being swallowed or deadlocking the dispatcher.
    /// </summary>
    private static async Task StartHostAsync(IHost host)
    {
        var diagnostics = host.Services.GetRequiredService<IDiagnosticsService>();
        try
        {
            await host.StartAsync();
            diagnostics.LogTrace("GrblPilot WPF App started.");
        }
        catch (Exception ex)
        {
            diagnostics.FatalError("Host start failed", ex, "Background services may not be running.");
        }
    }

    /// <summary>Wires the main window with its ViewModel and hands it to the application lifetime.</summary>
    private void ShowMainWindow()
    {
        // 'Shell.MainWindow' is qualified because Application.MainWindow is a property of this class.
        var window = _host!.Services.GetRequiredService<Shell.MainWindow>();
        var mainVm = _host.Services.GetRequiredService<MainViewModel>();
        var appConfig = _host!.Services.GetRequiredService<AppConfigViewModel>();
        window.DataContext = mainVm;
        window.WindowState = appConfig.StartMaximized ? WindowState.Maximized : WindowState.Normal;

        // Global Esc stops any active motion (jog, NC job, MDI/run, homing) anywhere in the shell,
        // without closing the main window.
        var controller = _host!.Services.GetService<Core.Protocol.IControllerProtocol>();
        GlobalEscapeShortcut.Attach(window, mainVm.Jog, mainVm.Status, allowClose: false, mainVm.Job, mainVm.MDI, controller);

        MainWindow = window;    // ShutdownMode = OnMainWindowClose
        window.Show();
    }

    /// <summary>
    /// Tears the host down. This is the last point at which the host can be disposed, so teardown is
    /// deliberately synchronous (the process exits right afterwards).
    /// </summary>
    protected override void OnExit(ExitEventArgs e)
    {
        var diagnostics = _host?.Services.GetService<IDiagnosticsService>();
        diagnostics?.LogTrace("GrblPilot WPF App shutting down.");

        if (_host is not null)
        {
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
                _fileLog?.Dispose();
                _fileLog = null;
                _host.Dispose();
            }
        }

        base.OnExit(e);
    }

    // ── Exception handlers (route to IDiagnosticsService) ─────────

    private void RegisterExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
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

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Diagnostics()?.FatalError("UI thread exception", e.Exception, "The exception was not handled.");
        e.Handled = true;
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        Diagnostics()?.FatalError("AppDomain Unhandled Exception", ex,
            e.IsTerminating ? "Application will terminate." : "Non-terminal.");
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Diagnostics()?.FatalError("Unobserved Task Exception", e.Exception,
            "A task threw an exception that was never observed.");
        e.SetObserved();
    }

    private IDiagnosticsService? Diagnostics() => _host?.Services.GetService<IDiagnosticsService>();
}
