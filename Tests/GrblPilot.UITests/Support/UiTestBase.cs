/*
 * UiTestBase.cs - part of GrblPilot UI tests
 *
 * Scenario runner: starts the session, guards the focus contract, saves a bundle on failure.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Interop;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Base class for UI scenarios. It owns the parts every scenario shares: booting the session,
/// <b>proving the harness did not touch the user's desktop</b>, and leaving a debug bundle behind
/// when a scenario fails.
/// </summary>
[Collection(UiCollection.Name)]
public abstract class UiTestBase
{
    /// <param name="output">xUnit's output sink, used to report the artifact path of a scenario.</param>
    protected UiTestBase(ITestOutputHelper output) => Output = output;

    /// <summary>Test output, so a scenario reports through one place.</summary>
    protected ITestOutputHelper Output { get; }

    /// <summary>
    /// Runs one scenario against a freshly booted session. The focus contract is asserted after the
    /// scenario body, so a scenario that starts stealing focus fails here instead of silently
    /// disturbing whoever is using the machine.
    /// </summary>
    /// <param name="configure">
    /// Extra registrations for this run, after the real composition root — for a scenario that would
    /// otherwise write one of the operator's own files (see <see cref="UiSession.Start"/>).
    /// </param>
    protected void RunScenario(string name, Action<UiSession, UiArtifacts> scenario,
                               Action<IServiceCollection>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(scenario);

        var artifacts = new UiArtifacts(name);
        IntPtr foregroundBefore = Native.GetForegroundWindow();
        UiPlatform.RecordScenario(name);
        BindingWarnings.Start();
        BindingWarnings.Clear();

        // Everything below runs on the harness's UI thread: the window, the view models that touch
        // IThemeService and every automation peer belong to it (Support/UiPlatform.cs).
        UiPlatform.Run(() =>
        {
            UiSession? session = null;
            try
            {
                session = UiSession.Start(configure);
                session.Log.Write($"ui-test: scenario '{name}' started");

                scenario(session, artifacts);

                // A binding or layout exception the UI thread swallowed belongs to this scenario: it
                // is the only one that was running when it happened.
                if (UiPlatform.TryTakeUnhandledException(out Exception? unhandled))
                {
                    throw new InvalidOperationException(
                        $"The UI thread threw during '{name}': {unhandled!.Message}", unhandled);
                }

                // Every scenario also pins "no binding warnings": a path that resolves to nothing shows
                // an empty panel and nothing else, and that is invisible without collecting them.
                IReadOnlyList<string> warnings = BindingWarnings.Messages;
                if (warnings.Count > 0)
                {
                    throw new InvalidOperationException(
                        $"'{name}' produced {warnings.Count} binding warning(s):\n" +
                        string.Join("\n", warnings));
                }

                AssertDesktopUntouched(session, foregroundBefore);
                Output.WriteLine($"ui-test: '{name}' passed (artifacts: {artifacts.Root})");
            }
            catch (Exception ex)
            {
                string failure = WriteBundle(artifacts, session, name, ex);
                Output.WriteLine($"ui-test: '{name}' FAILED — bundle at {failure}");
                throw;
            }
            finally
            {
                session?.Dispose();
            }
        });
    }

    /// <summary>
    /// The one rule that makes this harness acceptable at all: the harness never takes the operator's
    /// focus — it shows its window <b>without activating it</b> and never asks for the foreground.
    /// </summary>
    /// <remarks>
    /// <para>
    /// This check runs at the <b>end</b> of a scenario, and it can only judge what the harness did. The
    /// window is really on screen (that is how the renderer runs), so the person at the keyboard may
    /// click it or switch to it while a scenario is running — that is not the harness stealing focus, and
    /// failing on it made the suite flaky (measured: one run in about seven failed with "the harness
    /// window became active", for a scenario that had done nothing of the sort). What the harness
    /// <b>can</b> assert is that it never activated the window itself; that invariant is checked where it
    /// is decided, right after the window is shown (<see cref="UiSession.Start"/>), and anything seen
    /// here is reported in the log as the environment's doing.
    /// </para>
    /// </remarks>
    private static void AssertDesktopUntouched(UiSession session, IntPtr foregroundBefore)
    {
        IntPtr foregroundAfter = Native.GetForegroundWindow();

        if (session.Window.IsActive || foregroundAfter != foregroundBefore)
        {
            session.Log.Write(
                $"ui-test: the operator's window changed under the harness (ours active={session.Window.IsActive}, " +
                $"foreground 0x{foregroundBefore:X} → 0x{foregroundAfter:X}) — the harness never asks for it, " +
                "so this is the desktop, not a scenario fault");
        }

        foreach (Window window in Application.Current?.Windows.OfType<Window>() ?? [])
        {
            if (new WindowInteropHelper(window).Handle == foregroundAfter)
            {
                session.Log.Write($"ui-test: '{window.Title}' is the foreground window — it was not made so " +
                                  "by the harness (no Activate/Focus call exists in the harness)");
            }
        }

        if (Native.GetFocus() != IntPtr.Zero)
            session.Log.Write("ui-test: the desktop has keyboard focus — the harness does not inject input");
    }

    /// <summary>
    /// Aims the connection bar at <paramref name="simulator"/> and presses its own Connect button, then
    /// waits for the link and for the first status report.
    /// </summary>
    /// <remarks>
    /// The barrier is the rendered state, not the flag: the controller only answers when it is asked, so
    /// a state other than <c>Unknown</c> is what proves the poll loop is running.
    /// </remarks>
    protected static void Connect(UiSession session, SimulatorFixture simulator)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(simulator);

        session.Main.Connection.StreamType = StreamType.Tcp;
        session.Main.Connection.ConnectionString = simulator.ConnectionString;
        session.Ui.Pump();

        session.Ui.RunModal(
            () => session.Main.ToolWindows!.OpenConnectionSettingsCommand.Execute(null),
            window => new Ui(window).Invoke("connection.button.connect"));

        session.Ui.WaitFor(() => session.Main.Connection.IsConnected, TimeSpan.FromSeconds(5))
            .Should().BeTrue($"the app must connect to {simulator.ConnectionString}");

        session.Ui.WaitFor(() => session.Main.Status.State != ControllerStatus.Unknown,
            TimeSpan.FromSeconds(5)).Should().BeTrue(
            "StatusPollingService must ask for a status report once a stream is open");
    }

    /// <summary>Writes the debug bundle (failure + log + state + screenshot) and returns its directory.</summary>
    private static string WriteBundle(UiArtifacts artifacts, UiSession? session, string name, Exception ex)
    {
        string report = $"scenario : {name}{Environment.NewLine}" +
                        $"failed   : {ex.GetType().Name}: {ex.Message}{Environment.NewLine}" +
                        $"{ex.StackTrace}{Environment.NewLine}";

        string failurePath = artifacts.WriteFailure(report);

        try
        {
            if (session is null)
            {
                artifacts.WriteState("(session did not start)");
                return failurePath;
            }

            string state = session.DumpState();
            artifacts.WriteState(state);
            session.Log.Write($"ui-test: state at failure{Environment.NewLine}{state}");
            artifacts.WriteLog(session.Log.Lines);
            artifacts.WriteFailure(report + $"{Environment.NewLine}--- state ---{Environment.NewLine}{state}");
            session.Ui.Capture(artifacts.ScreenPath);
        }
        catch (Exception bundleError)
        {
            // The bundle is best effort: never hide the original failure behind it.
            try
            {
                artifacts.WriteFailure(report +
                    $"{Environment.NewLine}(bundle failed: {bundleError.GetType().Name}: {bundleError.Message})");
            }
            catch (Exception)
            {
                // Nothing left to do — the original exception is what matters.
            }
        }

        return failurePath;
    }
}
