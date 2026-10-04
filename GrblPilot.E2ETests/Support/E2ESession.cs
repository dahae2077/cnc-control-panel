using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Logging;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Avalonia.App.Shell;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using GrblPilot.UI.Features.AppConfig;
using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Shell;

namespace GrblPilot.E2ETests.Support;

/// <summary>
/// One end-to-end scenario run: a real controller simulator, the real application host
/// (the same composition root the app boots with) and the real main window, rendered
/// headless. Connecting is left to the scenario, so both the automatic path and the
/// toolbar button can be exercised.
/// </summary>
public sealed class E2ESession : IDisposable
{
    private readonly IHost _host;
    private readonly ILogSink? _previousSink;

    private E2ESession(LogCapture log, SimulatorFixture simulator, IHost host, ILogSink? previousSink)
    {
        Log = log;
        Simulator = simulator;
        _host = host;
        _previousSink = previousSink;

        Window = host.Services.GetRequiredService<MainWindow>();
        Window.DataContext = Main = host.Services.GetRequiredService<MainViewModel>();
        Window.Show();
        E2EInput.PumpFrame();

        Log.Write("e2e:", $"scenario host ready (simulator {Simulator.ConnectionString})");
    }

    /// <summary>Unified log capture (Avalonia + app diagnostics + simulator).</summary>
    public LogCapture Log { get; }

    /// <summary>In-process controller the app connects to over real TCP.</summary>
    public SimulatorFixture Simulator { get; }

    /// <summary>The application's main window, shown headless.</summary>
    public MainWindow Window { get; }

    public MainViewModel Main { get; }

    /// <summary>
    /// The host's services, for the few scenarios that have to reach a Core service directly
    /// (for example to hand the machine model the travel limits a controller would report).
    /// </summary>
    public IServiceProvider Services => _host.Services;

    public StatusViewModel Status => Main.Status;

    public JobViewModel Job => Main.Job;

    public ConnectionViewModel Connection => Main.Connection;

    /// <summary>Registered by the composition root, so never null in the app host.</summary>
    public GCodeListViewModel GCodeList => Main.GCodeList!;

    /// <summary>Registered by the composition root, so never null in the app host.</summary>
    public AppConfigViewModel AppConfig => Main.AppConfig!;

    /// <summary>
    /// Boots the harness: simulator first (so the app can connect), then the host, then the
    /// window. Avalonia's framework logger is redirected into the capture for the scenario.
    /// </summary>
    public static E2ESession Start()
    {
        var log = new LogCapture();
        var simulator = new SimulatorFixture(log);

        var previousSink = Logger.Sink;
        Logger.Sink = log;

        IHost host = Host.CreateDefaultBuilder([])
            .ConfigureServices(services => services.AddGrblPilotAvaloniaApp())
            .ConfigureLogging(logging =>
            {
                // Trace level: IDiagnosticsService logs the interesting startup detail there.
                logging.SetMinimumLevel(LogLevel.Trace);
                logging.AddProvider(log);
            })
            .Build();

        host.Start();

        return new E2ESession(log, simulator, host, previousSink);
    }

    /// <summary>Points the connection ViewModel at this session's simulator.</summary>
    public void PointConnectionAtSimulator()
    {
        Connection.StreamType = StreamType.Tcp;
        Connection.ConnectionString = Simulator.ConnectionString;
        E2EInput.PumpFrame();
    }

    /// <summary>
    /// Connects through the app's own command — the same path the toolbar button uses.
    /// <para>
    /// The command is deliberately not awaited: its continuations resume on the dispatcher,
    /// which <see cref="E2EInput.WaitFor"/> pumps while it waits. Blocking on an async call
    /// from the Avalonia UI thread would deadlock.
    /// </para>
    /// </summary>
    public bool Connect(TimeSpan timeout)
    {
        PointConnectionAtSimulator();
        _ = Connection.ConnectCommand.ExecuteAsync(null);
        return E2EInput.WaitFor(() => Connection.IsConnected, timeout);
    }

    /// <summary>Clicks the toolbar connect button and waits for the connection to report.</summary>
    public bool ConnectViaToolbar(TimeSpan timeout)
    {
        PointConnectionAtSimulator();

        Control? plug = Window.Find(c => c is Button { Content: string text } && text == "\U0001F50C");
        if (plug is null)
        {
            Log.Write("e2e:", "toolbar connect button not found");
            return false;
        }

        E2EInput.Click(Window, plug);
        return E2EInput.WaitFor(() => Connection.IsConnected, timeout);
    }

    /// <summary>
    /// Waits until the controller has reported its state, which only happens once a status
    /// report came back over TCP (i.e. the polling service is alive).
    /// </summary>
    public bool WaitForStatusReport(TimeSpan timeout) =>
        E2EInput.WaitFor(() => Status.GrblState != GrblStates.Unknown, timeout);

    /// <summary>Saves the current frame as a PNG artifact (best effort).</summary>
    public bool TryCaptureScreenshot(string path)
    {
        try
        {
            E2EInput.PumpFrame();
            using var frame = Window.CaptureRenderedFrame();
            if (frame is null)
                return false;

            frame.Save(path);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write("e2e:", $"screenshot failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    /// <summary>Human-readable snapshot of the state a failing scenario would care about.</summary>
    public string DumpState()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"simulator      : {Simulator.ConnectionString}");
        sb.AppendLine($"connected      : {Connection.IsConnected}  lastError='{Connection.LastError}'");
        sb.AppendLine($"grbl state     : {Status.GrblState} (substate {Status.Substate})");
        sb.AppendLine($"machine pos    : X={Status.MposX:F3} Y={Status.MposY:F3} Z={Status.MposZ:F3}");
        sb.AppendLine($"work pos       : X={Status.PosX:F3} Y={Status.PosY:F3} Z={Status.PosZ:F3}");
        sb.AppendLine($"signals        : limits X/Y/Z={Status.IsLimitX}/{Status.IsLimitY}/{Status.IsLimitZ} hold={Status.IsHold}");
        sb.AppendLine($"buffers        : rx={Status.RxBufferAvailable} plan={Status.PlanBufferAvailable}");
        sb.AppendLine($"job            : state={Job.State} file='{Job.FileName}' line={Job.CurrentLine}/{Job.TotalLines} {Job.ProgressPercent:F0}%");
        sb.AppendLine($"program list   : {GCodeList.Blocks.Count} block(s)");
        sb.AppendLine($"language       : index={AppConfig.SelectedLanguageIndex} of {AppConfig.Languages.Count}");
        sb.AppendLine($"main tab       : {Main.MainTabIndex}");
        return sb.ToString();
    }

    public void Dispose()
    {
        // Pump the dispatcher while the host stops: the hosted status-polling service is a
        // real background service, so its shutdown continuation must be allowed to run.
        try
        {
            Task stopping = _host.StopAsync();
            E2EInput.WaitFor(() => stopping.IsCompleted, TimeSpan.FromSeconds(5));
            stopping.GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Write("e2e:", $"host shutdown failed: {ex.GetType().Name}: {ex.Message}");
        }

        Logger.Sink = _previousSink;
        Simulator.Dispose();
        _host.Dispose();
    }
}
