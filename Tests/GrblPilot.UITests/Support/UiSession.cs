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
using System.Windows.Media;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Mdi;
using GrblPilot.UI.Services;
using GrblPilot.UI.Shell;
using GrblPilot.App;
using GrblPilot.App.Extensions;
using GrblPilot.App.Services;
using GrblPilot.App.Shell;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GrblPilot.UITests.Support;

/// <summary>
/// One UI scenario run: the real composition root, the real main window, shown <b>without</b> taking
/// focus (<c>ShowActivated=false</c>, <c>ShowInTaskbar=false</c>) so the renderer runs for real while
/// the user's desktop keeps its focus, keyboard and taskbar (measured).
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

    /// <summary>
    /// Opens the probing dialog — the one the jog panel's own button opens — and looks at it while it
    /// is up.
    /// </summary>
    /// <remarks>
    /// Probing is a modal since 2026-11-14, so a scenario that wants its panel on screen has to open
    /// the dialog rather than find the panel in the shell. <paramref name="inspect"/> runs on the
    /// dialog's own frame, where pumping (a capture, a wait) is safe.
    /// </remarks>
    public Window? OpenProbing(Action<Ui>? inspect = null) =>
        Ui.RunModal(() => Main.ToolWindows!.OpenProbingCommand.Execute(null),
                    window => inspect?.Invoke(new Ui(window)));

    /// <summary>The manual data input box.</summary>
    public MDIViewModel MDI => Main.MDI;

    /// <summary>The host's services, for scenarios that reach a Core service directly.</summary>
    public IServiceProvider Services => _host.Services;

    /// <summary>
    /// Boots the harness: the shared composition root, then the window. The window is shown so the
    /// renderer produces real pixels — a window that is never shown renders nothing at all
    /// (measured: 0 pixels).
    /// </summary>
    /// <param name="configure">
    /// Extra registrations for this run, after the real composition root. It exists for the services
    /// that keep the operator's own files: a scenario that saves settings or macros must not write the
    /// files someone has defined, so it registers the in-memory store instead — and then what the
    /// panel shows is the same for every run, which is what makes an assertion about an empty list
    /// mean anything. Everything else comes up exactly as production does.
    /// </param>
    public static UiSession Start(Action<IServiceCollection>? configure = null)
    {
        var log = new UiLogCapture();
        IHost host = Host.CreateDefaultBuilder([])
            .ConfigureServices(services =>
            {
                services.AddGrblPilotApp();
                configure?.Invoke(services);
                SimulatorOnlyNetwork.Apply(services); // last: no scenario may reach a real controller
            })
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

        // The shipped theme too: the Application is process-wide, so a scenario that switches it (or the
        // settings view that applies a preference) would leave the next one — and every screenshot it
        // captures — on the wrong theme. Measured: after one scenario ran, a later theme check saw Light.
        host.Services.GetRequiredService<IThemeService>().Apply(true);

        var window = host.Services.GetRequiredService<MainWindow>();
        var main = host.Services.GetRequiredService<MainViewModel>();
        window.DataContext = main;

        // The harness shows its windows offscreen and inactive; the log below keeps the facts a
        // failing scenario needs (visible? active? which theme?).
        WpfHost.ShowOffscreen(window);

        var session = new UiSession(host, log, window, main);
        session.Ui.Pump();
        session.Log.Write($"ui-session: window shown (visible={window.IsVisible}, active={window.IsActive}), " +
                          $"theme={Application.Current?.ThemeMode}, " +
                          $"appConfigIsDark={main.AppConfig?.IsDarkTheme}, " +
                          $"appConfigIsLight={main.AppConfig?.IsLightTheme}");

        // The focus contract, checked where the harness decides it: the window is really on screen (the
        // renderer has to run), so whether it takes focus is only under our control at the moment it
        // appears. Afterwards the operator may click it — that is not the harness taking their focus.
        window.IsActive.Should().BeFalse(
            "the harness window must be shown without taking the operator's focus (ShowActivated=false); " +
            "anything after this moment is the desktop's doing, not the harness's");

        return session;
    }

    /// <summary>Human-readable snapshot of the state a failing scenario would care about.</summary>
    /// <remarks>
    /// A failure report is only useful if it says what the app was doing, so this carries the values a
    /// scenario asserts on: the controller's state and position, the job's state and progress, and the
    /// link. It is the first thing to read in <c>state.txt</c>.
    /// </remarks>
    public string DumpState()
    {
        var text = new StringBuilder();
        text.AppendLine($"window      : visible={Window.IsVisible} active={Window.IsActive} " +
                        $"title='{Window.Title}' size={Window.ActualWidth:F0}x{Window.ActualHeight:F0}");
        text.AppendLine($"view model  : title='{Main.WindowTitle}' mainTab={Main.MainTabIndex} " +
                        $"gcodeAreaTab={Main.GcodeAreaTabIndex}");
        var mainTabs = Ui.Find("shell.tabs.main") as TabControl;
        text.AppendLine($"tabs        : {mainTabs?.Items.Count ?? 0} main tab(s), " +
                        $"{Ui.FindAll<System.Windows.Controls.TabItem>().Count()} tab item(s) in the tree");

        text.AppendLine($"connection  : connected={Main.Connection.IsConnected} " +
                        $"type={Main.Connection.StreamType} " +
                        $"target='{Main.Connection.ConnectionString}' " +
                        $"lastError='{Main.Connection.LastError}'");
        text.AppendLine($"controller  : state={Status.State} mpos=({Status.MposX:F3}, {Status.MposY:F3}, " +
                        $"{Status.MposZ:F3}) wpos=({Status.PosX:F3}, {Status.PosY:F3}, {Status.PosZ:F3}) " +
                        $"rx={Status.RxBufferAvailable} plan={Status.PlanBufferAvailable} " +
                        $"message='{Status.Message}'");
        text.AppendLine($"job         : state={Job.State} file='{Job.FileName}' lines={Job.TotalLines} " +
                        $"current={Job.CurrentLine} progress={Job.ProgressPercent:F1}% " +
                        $"silent={Job.IsControllerSilent} title='{Job.Title}'");
        text.AppendLine($"job gates   : canStart={Job.CanStart} canCycleStart={Job.CanCycleStart} " +
                        $"canResume={Job.CanResume} canStop={Job.CanStop} " +
                        $"startCommandCanExecute={Job.StartJobCommand.CanExecute(null)} " +
                        $"startButtonEnabled={StartButtonEnabled()}");
        text.AppendLine($"theme       : {Application.Current?.ThemeMode}");
        text.AppendLine($"scenarios   : {string.Join(" → ", UiPlatform.ScenarioHistory)}");
        return text.ToString();
    }

    /// <summary>
    /// The cycle-start button as rendered, with the ancestors that could be holding it down: an
    /// element's effective <c>IsEnabled</c> is its own value <b>and</b> every ancestor's, so a button
    /// can measure false while its own binding says true (measured on a reset).
    /// </summary>
    private string StartButtonEnabled()
    {
        List<DependencyObject> matches = Ui.FindAllAnywhere<DependencyObject>()
            .Where(element => System.Windows.Automation.AutomationProperties.GetAutomationId(element)
                              == "job.button.cycleStart")
            .ToList();

        if (matches.Count == 0)
            return "not in the tree";

        if (matches[0] is not System.Windows.Controls.Control console)
            return $"{matches.Count} match(es), first is not a Control";

        var chain = new List<string>();
        DependencyObject? node = console;

        while (node is not null && chain.Count < 8)
        {
            if (node is System.Windows.Controls.Control control && !control.IsEnabled)
            {
                string name = control is FrameworkElement element && !string.IsNullOrEmpty(element.Name)
                    ? $"{control.GetType().Name}#{element.Name}"
                    : control.GetType().Name;

                chain.Add(name);
            }

            node = node is Visual
                ? VisualTreeHelper.GetParent(node)
                : LogicalTreeHelper.GetParent(node);
        }

        System.Windows.Data.BindingExpression? expression = System.Windows.Data.BindingOperations
            .GetBindingExpression(console, System.Windows.Controls.Control.IsEnabledProperty);

        string data = console.DataContext switch
        {
            JobViewModel job => $"JobViewModel(canCycleStart={job.CanCycleStart}, " +
                                $"canStart={job.CanStart}, state={job.State})",
            null => "null",
            var other => other.GetType().Name,
        };

        string command = console is System.Windows.Controls.Primitives.ButtonBase button
            ? $"command={button.Command?.GetType().Name ?? "none"} " +
              $"canExecute={button.Command?.CanExecute(button.CommandParameter)} " +
              $"isStartCommand={ReferenceEquals(button.Command, Job.StartJobCommand)}"
            : "not a ButtonBase";

        return $"{console.IsEnabled} (matches={matches.Count}, loaded={console.IsLoaded}, " +
               $"visible={console.Visibility}, binding='{expression?.ParentBinding.Path.Path ?? "none"}', " +
               $"bindingStatus={expression?.Status.ToString() ?? "no expression"}, " +
               $"dataContext={data}, {command}, " +
               $"self+ancestorsDisabled=[{string.Join(" < ", chain)}])";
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
