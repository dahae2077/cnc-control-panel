/*
 * App.xaml.cs - part of the GrblPilot viewer harness
 *
 * The harness composition: the real GCodeViewerViewModel and ToolpathCanvas, with the job runner
 * replaced by a scripted one. It also implements --measure, which injects a program, runs it, prints
 * the frame rate and exits — the number that goes into the docs instead of a guess.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Job;
using GrblPilot.UI.Services;
using GrblPilot.Wpf.App;
using GrblPilot.Wpf.App.Extensions;
using GrblPilot.Wpf.App.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GrblPilot.Wpf.ViewerHarness;

/// <summary>
/// The harness application. Frame rate is the reason it exists: the viewer can be the slow part of a
/// job, and this window says so with a number while the app's own window cannot (docs/project-status.md
/// §3.9 — the viewer alone was measured at 36–42 FPS with 50,000 segments).
/// </summary>
public partial class App : Application
{
    private ServiceProvider? _services;

    /// <inheritdoc />
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppThemes.Install(this);
        _services = BuildServices();
        _services.GetRequiredService<ILocalizationService>().Apply(LocalizationService.DefaultCulture);

        var viewModel = _services.GetRequiredService<ViewerHarnessViewModel>();
        var window = new MainWindow { DataContext = viewModel };

        Measurement? measurement = Measurement.Parse(e.Args);
        SpinMeasurement? spin = SpinMeasurement.Parse(e.Args);

        if (measurement is not null || spin is not null)
        {
            // A measuring run must not take the operator's focus: the window is shown for real (the
            // renderer runs) but never activated.
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
        }

        MainWindow = window;
        window.Show();

        if (measurement is not null)
            StartMeasurement(viewModel, measurement);

        spin?.Start(window, viewModel);
    }

    /// <inheritdoc />
    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    /// <summary>
    /// Core services plus the harness overrides. <c>AddGrblPilotWpfApp</c> is the application's own
    /// composition, so the viewer under test is wired exactly as it ships; the scripted runner and
    /// the scripted link are registered <b>after</b> it, which is what makes them win the single
    /// resolves of <see cref="IJobRunner"/> and <see cref="ICommunicationStream"/>. The viewer
    /// follows the coordinates the controller reports, so the harness has to be the controller.
    /// </summary>
    private static ServiceProvider BuildServices()
    {
        var services = new ServiceCollection();

        services.AddGrblPilotWpfApp();
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));

        services.AddSingleton<ScriptedJobRunner>();
        services.AddSingleton<IJobRunner>(provider => provider.GetRequiredService<ScriptedJobRunner>());

        services.AddSingleton<ScriptedCommunicationStream>();
        services.AddSingleton<ICommunicationStream>(provider => provider.GetRequiredService<ScriptedCommunicationStream>());

        services.AddSingleton<ViewerHarnessViewModel>();

        return services.BuildServiceProvider();
    }

    /// <summary>Injects the program, runs it, and reports the frame rate after the measuring window.</summary>
    private void StartMeasurement(ViewerHarnessViewModel viewModel, Measurement measurement)
    {
        viewModel.ResetFrameStatistics();
        viewModel.GenerateCommand.Execute(measurement.Lines);
        viewModel.StartCommand.Execute(null);

        var timer = new DispatcherTimer(
            TimeSpan.FromSeconds(measurement.Seconds),
            DispatcherPriority.Background,
            (_, _) => Report(viewModel, measurement),
            Dispatcher.CurrentDispatcher);

        timer.Start();
    }

    private void Report(ViewerHarnessViewModel viewModel, Measurement measurement)
    {
        string report =
            $"viewer harness: {measurement.Lines:N0} lines, {measurement.Seconds} s — " +
            $"segments {viewModel.Viewer.SegmentCount:N0}, " +
            $"FPS average {viewModel.AverageFramesPerSecond:F1}, " +
            $"minimum {viewModel.MinimumFramesPerSecond:F1}, " +
            $"last {viewModel.FramesPerSecond:F1}, " +
            $"frames {viewModel.FrameCount:N0}, " +
            $"line {viewModel.CurrentLine:N0}/{viewModel.TotalLines:N0}";

        Write(report);
        Shutdown();
    }

    /// <summary>
    /// Prints to the console the harness was started from (a WinExe has none of its own) and to a file,
    /// so the number can be read back either way.
    /// </summary>
    private static void Write(string report)
    {
        AttachConsole(AttachParentProcess);
        Console.WriteLine(report);
        Console.Out.Flush();

        File.WriteAllText(
            Path.Combine(Path.GetTempPath(), "grblpilot-viewer-harness.txt"), report);
    }

    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);

    /// <summary>What <c>--measure</c> asked for.</summary>
    private sealed record Measurement(int Lines, int Seconds)
    {
        private const int DefaultSeconds = 10;
        private const int DefaultLines = 50_000;

        /// <summary>
        /// Reads <c>--measure[=lines][:seconds]</c> (for example <c>--measure=50000:10</c>), or
        /// <c>null</c> when the harness was started for interactive use.
        /// </summary>
        public static Measurement? Parse(string[] args)
        {
            string? option = args.FirstOrDefault(a => a.StartsWith("--measure", StringComparison.Ordinal));

            if (option is null)
                return null;

            string[] parts = option.Split('=', 2).ElementAtOrDefault(1)?.Split(':') ?? [];

            return new Measurement(
                ParseNumber(parts.ElementAtOrDefault(0), DefaultLines),
                ParseNumber(parts.ElementAtOrDefault(1), DefaultSeconds));
        }

        private static int ParseNumber(string? text, int fallback) =>
            int.TryParse(text, out int value) && value > 0 ? value : fallback;
    }
}
