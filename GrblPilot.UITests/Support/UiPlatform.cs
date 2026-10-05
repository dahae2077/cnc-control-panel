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
    private static Dispatcher? _dispatcher;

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
            // take the process down with it.
            _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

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
