/*
 * UiSession.cs - part of GrblPilot UI tests
 *
 * One scenario run: the real application host, shown in an inactive window.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Text;
using System.Windows;
using System.Windows.Controls;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Mdi;
using GrblPilot.UI.Services;
using GrblPilot.UI.Shell;
using GrblPilot.Wpf.App;
using GrblPilot.Wpf.App.Extensions;
using GrblPilot.Wpf.App.Services;
using GrblPilot.Wpf.App.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GrblPilot.UITests.Support;

/// <summary>
/// One UI scenario run: the real composition root, the real main window, shown <b>without</b> taking
/// focus (<c>ShowActivated=false</c>, <c>ShowInTaskbar=false</c>) so the renderer runs for real while
/// the user's desktop keeps its focus, keyboard and taskbar (measured — design §6.2).
/// </summary>
public sealed class UiSession : IDisposable
{
    private readonly IHost _host;

    private UiSession(IHost host, UiLogCapture log, MainWindow window, MainViewModel main)
    {
        _host = host;
        Log = log;
        Window = window;
        Main = main;
        Ui = new Ui(window);
    }

    /// <summary>Application diagnostics for this run (the <c>log.txt</c> of the bundle).</summary>
    public UiLogCapture Log { get; }

    /// <summary>The application's main window, shown and rendered for real.</summary>
    public MainWindow Window { get; }

    /// <summary>The shell ViewModel.</summary>
    public MainViewModel Main { get; }

    /// <summary>Query and interaction surface, keyed on <c>AutomationId</c>.</summary>
    public Ui Ui { get; }

    /// <summary>The machine status the readouts follow.</summary>
    public StatusViewModel Status => Main.Status;

    /// <summary>The running program.</summary>
    public JobViewModel Job => Main.Job;

    /// <summary>The jog panel's step, feed and commands.</summary>
    public JogViewModel Jog => Main.Jog;

    /// <summary>The manual data input box.</summary>
    public MDIViewModel MDI => Main.MDI;

    /// <summary>The host's services, for scenarios that reach a Core service directly.</summary>
    public IServiceProvider Services => _host.Services;

    /// <summary>
    /// Boots the harness: the shared composition root, then the window. The window is shown so the
    /// renderer produces real pixels — a window that is never shown renders nothing at all
    /// (measured: 0 pixels).
    /// </summary>
    public static UiSession Start()
    {
        var log = new UiLogCapture();
        IHost host = Host.CreateDefaultBuilder([])
            .ConfigureServices(services => services.AddGrblPilotWpfApp())
            .ConfigureLogging(logging =>
            {
                // Trace level: IDiagnosticsService logs the interesting startup detail there.
                logging.SetMinimumLevel(LogLevel.Trace);
                logging.AddProvider(log);
            })
            .Build();

        host.Start();

        // Resources and the default culture: production does this in App.OnStartup, and a scenario
        // must see the same strings the user would. Idempotent, so repeated sessions are fine.
        AppThemes.Install(Application.Current!);
        host.Services.GetRequiredService<ILocalizationService>()
            .Apply(LocalizationService.DefaultCulture);

        var window = host.Services.GetRequiredService<MainWindow>();
        var main = host.Services.GetRequiredService<MainViewModel>();
        window.DataContext = main;

        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.Show();

        var session = new UiSession(host, log, window, main);
        session.Ui.Pump();
        session.Log.Write($"ui-session: window shown (visible={window.IsVisible}, active={window.IsActive})");
        return session;
    }

    /// <summary>Human-readable snapshot of the state a failing scenario would care about.</summary>
    public string DumpState()
    {
        var text = new StringBuilder();
        text.AppendLine($"window      : visible={Window.IsVisible} active={Window.IsActive} " +
                        $"title='{Window.Title}' size={Window.ActualWidth:F0}x{Window.ActualHeight:F0}");
        text.AppendLine($"view model  : title='{Main.WindowTitle}' mainTab={Main.MainTabIndex} " +
                        $"gcodeAreaTab={Main.GcodeAreaTabIndex} quickPanel='{Main.QuickPanel}'");
        var mainTabs = Ui.Find("shell.tabs.main") as TabControl;
        text.AppendLine($"tabs        : {mainTabs?.Items.Count ?? 0} main tab(s), " +
                        $"{Ui.FindAll<System.Windows.Controls.TabItem>().Count()} tab item(s) in the tree");
        return text.ToString();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Window.Close();
            Ui.Pump();
        }
        catch (Exception ex)
        {
            Log.Write($"ui-session: window close failed: {ex.GetType().Name}: {ex.Message}");
        }

        try
        {
            // Pump while the host stops: background services signal their shutdown by continuing on
            // this dispatcher, and blocking here without pumping would stall them.
            Task stopping = _host.StopAsync();
            DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            while (!stopping.IsCompleted && DateTime.UtcNow < deadline)
                Ui.Pump();

            stopping.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Write($"ui-session: host shutdown failed: {ex.GetType().Name}: {ex.Message}");
        }

        _host.Dispose();
    }
}
