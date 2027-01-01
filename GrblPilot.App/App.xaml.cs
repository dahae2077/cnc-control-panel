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
    private const string NoAutoConnectArg = "--no-auto-connect";

    private IHost? _host;
    private Task? _hostStartup;
    private PortableFileLog? _fileLog;
    private DiagnosticReportService? _diagnosticReportService;
    private bool _skipControllerAutoConnect;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterExceptionHandlers();

        try
        {
            // Resources first: the views are loaded while the window is created below.
            AppThemes.Install(this);

            _skipControllerAutoConnect = e.Args.Any(a =>
                string.Equals(a, NoAutoConnectArg, StringComparison.OrdinalIgnoreCase));
            string[] hostArgs = e.Args
                .Where(a => !string.Equals(a, NoAutoConnectArg, StringComparison.OrdinalIgnoreCase))
                .ToArray();

            _host = BuildHost(hostArgs);
            ProductionServiceGuard.Verify(_host.Services);
            _fileLog = PortableFileLog.Attach(_host.Services.GetRequiredService<IDiagnosticsService>());
            _diagnosticReportService = new DiagnosticReportService(
                _host.Services.GetRequiredService<IDiagnosticsService>(),
                _host.Services.GetService<Infrastructure.ICommunicationService>(),
                _host.Services.GetService<Core.Protocol.IControllerProtocol>());
            BindingTraceListener.Install(Diagnostics);
            _hostStartup = StartHostAsync(_host);

            // Default language first: creating the ViewModels applies the user's persisted
            // selection (AppConfig), which must win over appsettings.
            ApplyConfiguredCulture();
            ShowMainWindow();
            MarkUpdateStartupVerified();
            ShowConnectionDialogOnStartup();
            ScheduleStartupAutoConnect();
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

        if (_skipControllerAutoConnect)
        {
            Diagnostics()?.LogTrace($"[Discovery] Startup connection dialog skipped by command-line argument ({NoAutoConnectArg}).");
            return;
        }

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
    /// Runs startup auto-connect as a single sequential pipeline so debug simulator connect and
    /// LAN UDP auto-discovery never race with each other or with the open connection dialog.
    /// </summary>
    private void ScheduleStartupAutoConnect()
    {
        if (_host is null)
            return;

        var config = _host.Services.GetRequiredService<IConfiguration>();
        var mainVm = _host.Services.GetRequiredService<MainViewModel>();
        var services = _host.Services;
        var diagnostics = _host.Services.GetRequiredService<IDiagnosticsService>();
        bool skipControllerAutoConnect = _skipControllerAutoConnect;

        var simulator = config.GetSection("Simulator");
        bool runSimulator = false;
        int simDelayMs = 0;
#if DEBUG
        runSimulator = simulator.GetValue("Enabled", false) && simulator.GetValue("AutoConnect", false);
        simDelayMs = simulator.GetValue("StartupDelayMs", 2000);
#endif

        var discovery = config.GetSection("Discovery");
        bool runDiscovery = !skipControllerAutoConnect
            && discovery.GetValue("Enabled", false)
            && discovery.GetValue("AutoConnect", false);
        int discoveryDelayMs = discovery.GetValue("StartupDelayMs", 3000);

        if (skipControllerAutoConnect)
            diagnostics.LogTrace($"[Discovery] Auto-connect bypassed by command-line argument ({NoAutoConnectArg}).");

        if (!runSimulator && !runDiscovery)
            return;

        _ = Task.Run(async () =>
        {
            int elapsedMs = 0;

            if (runSimulator)
            {
                if (simDelayMs > 0)
                {
                    await Task.Delay(simDelayMs);
                    elapsedMs += simDelayMs;
                }

                try
                {
                    if (await DebugAutoConnect.RunAsync(config, mainVm, services, diagnostics))
                        return;
                }
                catch (Exception ex)
                {
                    diagnostics.LogWarning($"[DEBUG] Auto-connect failed: {ex.Message}");
                }
            }

            if (!runDiscovery)
                return;

            int remainingDelayMs = discoveryDelayMs - elapsedMs;
            if (remainingDelayMs > 0)
                await Task.Delay(remainingDelayMs);

            try
            {
                await ControllerAutoConnect.RunAsync(config, mainVm, services, diagnostics);
            }
            catch (Exception ex)
            {
                diagnostics.LogWarning($"[Discovery] Auto-connect failed: {ex.Message}");
            }
        });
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
        if (_diagnosticReportService is not null)
        {
            _diagnosticReportService.SetActiveJobProvider(() =>
                $"File={(string.IsNullOrEmpty(mainVm.Job.FileName) ? "(none)" : mainVm.Job.FileName)}\nPath={(string.IsNullOrEmpty(mainVm.Job.FilePath) ? "(none)" : mainVm.Job.FilePath)}\nLine={mainVm.Job.CurrentLine} / {mainVm.Job.TotalLines}\nState={mainVm.Job.State}");
        }
        if (mainVm.ToolWindows is not null)
        {
            mainVm.ToolWindows.DiagnosticReportRequested = () => _ = OpenDiagnosticReportAsync(
                DiagnosticReportSource.Combined,
                "통합 진단 리포트",
                "현재 연결된 펌웨어($I, $DIAG, $$)와 조작반 로그를 수집했습니다.");
        }
        window.DataContext = mainVm;

        // Global Esc stops any active motion (jog, NC job, MDI/run, homing) anywhere in the shell,
        // without closing the main window.
        var controller = _host!.Services.GetService<Core.Protocol.IControllerProtocol>();
        GlobalEscapeShortcut.Attach(window, mainVm.Jog, mainVm.Status, allowClose: false, mainVm.Job, mainVm.MDI, controller);

        MainWindow = window;    // ShutdownMode = OnMainWindowClose
#if DEBUG
        PositionOnPrimaryMonitor(window);
#endif
        window.Show();
    }

#if DEBUG
    /// <summary>
    /// Centers the main window on the primary monitor in Debug builds so its startup location
    /// stays predictable regardless of where the cursor or active window happens to be.
    /// Release builds are intentionally untouched.
    /// </summary>
    private static void PositionOnPrimaryMonitor(Window window)
    {
        Rect workArea = SystemParameters.WorkArea;
        if (workArea.Width <= 0 || workArea.Height <= 0)
            return;

        double width = Math.Min(window.Width, workArea.Width);
        double height = Math.Min(window.Height, workArea.Height);

        window.WindowStartupLocation = WindowStartupLocation.Manual;
        window.Width = width;
        window.Height = height;
        window.Left = workArea.Left + (workArea.Width - width) / 2.0;
        window.Top = workArea.Top + (workArea.Height - height) / 2.0;
    }
#endif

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
        Diagnostics()?.LogWarning($"UI thread unhandled exception: {e.Exception}");
        e.Handled = true;
        _ = OpenDiagnosticReportAsync(
            DiagnosticReportSource.Combined,
            "조작반 예외 발생 (UI)",
            "처리되지 않은 예외가 발생했습니다. 아래 진단 데이터를 저장하거나 추후 전송할 수 있습니다.",
            e.Exception,
            saveCrashSnapshot: true);
    }

    private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        Diagnostics()?.LogWarning($"AppDomain unhandled exception (terminating={e.IsTerminating}): {ex}");

        if (_diagnosticReportService is not null)
        {
            var bundle = new DiagnosticReportBundle
            {
                Source = DiagnosticReportSource.App,
                Title = "조작반 치명적 예외 (AppDomain)",
                Summary = e.IsTerminating ? "응용 프로그램이 종료됩니다." : "비종료 예외가 발생했습니다.",
                AppVersion = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0.1.0",
                OsVersion = Environment.OSVersion.VersionString,
                UnhandledExceptionText = ex?.ToString(),
                AppLogEntries = Diagnostics()?.GetEntries() ?? Array.Empty<string>(),
                CommTraceEntries = _diagnosticReportService.GetCommTraceSnapshot(),
                ActiveJobInfo = _diagnosticReportService.GetActiveJobSnapshot(),
                ControllerConnected = _diagnosticReportService.IsControllerConnected
            };
            _diagnosticReportService.WriteSnapshotToLogs(bundle, "crash");
        }
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Diagnostics()?.LogWarning($"Unobserved task exception: {e.Exception}");
        if (_diagnosticReportService is not null)
        {
            var bundle = new DiagnosticReportBundle
            {
                Source = DiagnosticReportSource.App,
                Title = "백그라운드 작업 예외 (Task)",
                Summary = "관찰되지 않은 비동기 작업 예외가 발생했습니다.",
                AppVersion = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "0.1.0",
                OsVersion = Environment.OSVersion.VersionString,
                UnhandledExceptionText = e.Exception.ToString(),
                AppLogEntries = Diagnostics()?.GetEntries() ?? Array.Empty<string>(),
                CommTraceEntries = _diagnosticReportService.GetCommTraceSnapshot(),
                ActiveJobInfo = _diagnosticReportService.GetActiveJobSnapshot(),
                ControllerConnected = _diagnosticReportService.IsControllerConnected
            };
            _diagnosticReportService.WriteSnapshotToLogs(bundle, "crash");
        }
        e.SetObserved();
    }

    private async Task OpenDiagnosticReportAsync(
        DiagnosticReportSource source,
        string title,
        string summary,
        Exception? exception = null,
        bool saveCrashSnapshot = false)
    {
        if (_diagnosticReportService is null)
            return;

        DiagnosticReportSource effectiveSource = exception is not null && !_diagnosticReportService.IsControllerConnected
            ? DiagnosticReportSource.App
            : source;

        DiagnosticReportBundle bundle = await _diagnosticReportService.CollectAsync(
            effectiveSource, title, summary, exception);

        if (saveCrashSnapshot)
            _diagnosticReportService.WriteSnapshotToLogs(bundle, "crash");

        await Dispatcher.InvokeAsync(() => _diagnosticReportService.ShowWindow(bundle, MainWindow));
    }

    private IDiagnosticsService? Diagnostics() => _host?.Services.GetService<IDiagnosticsService>();
}
