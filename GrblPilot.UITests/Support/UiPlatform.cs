/*
 * UiPlatform.cs - part of GrblPilot UI tests
 *
 * Owns the process-wide WPF platform: one STA thread, one dispatcher, one Application.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;

namespace GrblPilot.UITests.Support;

/// <summary>
/// The harness's UI thread. WPF allows exactly one <see cref="Application"/> per process and pins it
/// to the thread that created it, so the platform — not the test framework — has to own that thread.
/// </summary>
/// <remarks>
/// Why not <c>[WpfFact]</c>: <c>Xunit.StaFact</c> gives every test a fresh STA thread while
/// <see cref="Application.Current"/> survives between them, so from the second test on the VM's
/// <c>IThemeService</c> hits <c>VerifyAccess</c> and fails (measured). One thread for the whole
/// process removes that class of flakiness entirely.
/// </remarks>
public static class UiPlatform
{
    private static readonly object Gate = new();
    private static readonly List<string> History = new();
    private static Dispatcher? _dispatcher;
    private static Exception? _unhandled;

    /// <summary>
    /// Remembers that a scenario ran. Scenarios share one process-wide application, so a state that
    /// leaks (a theme, a culture, a saved setting) shows up as a failure in a *different* scenario —
    /// the history is what names the one that left it behind.
    /// </summary>
    public static void RecordScenario(string name)
    {
        lock (Gate)
        {
            History.Add(name);

            if (History.Count > 20)
                History.RemoveAt(0);
        }
    }

    /// <summary>The scenarios that ran, newest last.</summary>
    public static IReadOnlyList<string> ScenarioHistory
    {
        get
        {
            lock (Gate)
                return History.ToList();
        }
    }

    /// <summary>
    /// Takes the exception the UI thread hit outside any scenario body, if there was one.
    /// </summary>
    /// <remarks>
    /// An unhandled exception on the dispatcher would otherwise end the UI thread and kill the whole
    /// test run — one broken binding would hide every other scenario's result. The platform keeps the
    /// dispatcher alive and hands the exception to the scenario that was running, which is where the
    /// failure belongs (measured: a read-only binding on <c>ToggleButton.IsChecked</c> did exactly
    /// that).
    /// </remarks>
    public static bool TryTakeUnhandledException(out Exception? exception)
    {
        lock (Gate)
        {
            exception = _unhandled;
            _unhandled = null;
            return exception is not null;
        }
    }

    /// <summary>
    /// Runs <paramref name="action"/> on the UI thread and rethrows whatever it threw there, so a
    /// scenario failure stays the failure the test reports.
    /// </summary>
    public static void Run(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        Dispatcher dispatcher = Dispatcher;
        if (dispatcher.CheckAccess())
        {
            action();
            return;
        }

        ExceptionDispatchInfo? failure = null;
        dispatcher.Invoke(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                failure = ExceptionDispatchInfo.Capture(ex);
            }
        });

        failure?.Throw();
    }

    private static Dispatcher Dispatcher
    {
        get
        {
            lock (Gate)
                return _dispatcher ??= StartUiThread();
        }
    }

    /// <summary>
    /// Starts the UI thread: it creates the application (so <c>Application.Current</c> and its
    /// dispatcher belong to this thread for the rest of the process) and then pumps forever.
    /// </summary>
    private static Dispatcher StartUiThread()
    {
        var ready = new TaskCompletionSource<Dispatcher>();

        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;

            // ShutdownMode is explicit: scenarios close the window between runs, and that must not
            // take the process down with it. ThemeMode mirrors App.xaml — the harness must render what
            // the operator sees, and a bare Application would fall back to the system theme, so the
            // captured PNG would show a different application than the one being shipped (measured:
            // the selected tab came out near-white under the light default while App.xaml requests
            // Dark). ThemeMode is the experimental API the production App.xaml also uses; the test
            // project suppresses WPF0001 for it.
            _ = new Application
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown,
                ThemeMode = ThemeMode.Dark,
            };

            // Keep the thread alive when the UI throws (a broken binding, for example) and hand the
            // exception to the scenario that was running — otherwise one defect kills the whole run.
            dispatcher.UnhandledException += (_, args) =>
            {
                lock (Gate)
                    _unhandled ??= args.Exception;

                args.Handled = true;
            };

            ready.TrySetResult(dispatcher);
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "GrblPilot.UI",
        };

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();

        return ready.Task.GetAwaiter().GetResult();
    }
}
