/*
 * ProgramAndConnectionUiTests.cs - part of GrblPilot UI tests
 *
 * Program listing, a controller reset during a job, and connecting straight from the Connect menu.
 * Each one pins a path the operator actually takes, not a view model call.
 *
 * v0.04 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows.Controls;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>Loading, unloading, resetting and connecting — the four paths that used to break silently.</summary>
[Collection(UiCollection.Name)]
public sealed class ProgramAndConnectionUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void LoadingAFile_FillsTheListing_WhichUnloadingClears() =>
        RunScenario("job-listing-unload", (session, artifacts) =>
        {
            string path = Write(artifacts, ["G21", "G0 X0 Y0", "G1 Z-1 F100", "M2"]);

            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"loading must publish the line total\n{session.DumpState()}");

            session.Job.TotalLines.Should().Be(4);
            session.Job.FileName.Should().Be(Path.GetFileName(path));

            session.Ui.SelectTab("grbl.subtab.program");
            session.Ui.Require<DataGrid>("gcode.list").Items.Count.Should().Be(4,
                "the rendered listing must show the loaded program");

            // Unloading is a real path (the File menu binds it): the listing and the total must follow.
            session.Job.UnloadFileCommand.Execute(null);

            session.Ui.WaitFor(() => session.Job.TotalLines == 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"unloading must drop the total\n{session.DumpState()}");

            session.Job.FileName.Should().BeEmpty();
            session.Ui.Require<DataGrid>("gcode.list").Items.Count.Should().Be(0,
                "the listing must be empty after unloading");
        });

    /// <summary>
    /// Once the connection settings are typed in, connecting is one press with no dialog in the way: the
    /// Connect menu's own item does it.
    /// </summary>
    /// <remarks>
    /// This scenario used to press the icon toolbar's connect button (<c>shell.toolbar.connect</c>). That
    /// toolbar is gone — six 32x28 glyphs, mouse-sized targets on a touch panel (MainWindow.xaml,
    /// 2026-10-06) — and the menu item is what replaced it. The scenario was left pointing at the deleted
    /// id, so it had been failing ever since; the assertions here are the ones it always made.
    /// </remarks>
    [Fact]
    public void TheConnectMenuItem_ReachesTheController() =>
        RunScenario("connect-via-menu", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);

            session.Main.Connection.StreamType = StreamType.Tcp;
            session.Main.Connection.ConnectionString = simulator.ConnectionString;
            session.Ui.Pump();

            session.Ui.RunModal(
                () =>
                {
                    session.Ui.Invoke("shell.menu.connect");
                    session.Ui.Invoke("shell.menu.connect.connect");
                },
                window => new Ui(window).Invoke("connection.button.connect"));

            session.Ui.WaitFor(() => session.Main.Connection.IsConnected, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the Connect menu must open the connection\n" + session.DumpState());

            session.Ui.WaitFor(() => session.Status.State != ControllerStatus.Unknown,
                    TimeSpan.FromSeconds(5))
                .Should().BeTrue("a status report must come back over TCP\n" + session.DumpState());

            session.Status.State.Should().Be(ControllerStatus.Idle);
            session.Ui.Capture(artifacts.ScreenPath);
        });

    [Fact]
    public void ResetWhileAJobRuns_StopsTheJob_AndTheAppKeepsWorking() =>
        RunScenario("reset-stops-the-job", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            string path = WriteSlowProgram(artifacts);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the program must load first\n{session.DumpState()}");
            session.Ui.Invoke("job.button.cycleStart");

            session.Ui.WaitFor(() => session.Job.State == JobState.Running, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the job must start\n{session.DumpState()}");

            session.Ui.Invoke("grbl.button.reset");

            session.Ui.WaitFor(() => session.Job.State is JobState.Idle or JobState.Error,
                    TimeSpan.FromSeconds(15))
                .Should().BeTrue("a reset ends the program, so the job must stop instead of waiting for " +
                                 "an acknowledgement that can never come\n" + session.DumpState());

            session.Log.Lines.Any(line => line.Contains("RESET")).Should().BeTrue(
                "the reset must have reached the controller");

            session.Ui.WaitFor(() => session.Status.State == ControllerStatus.Idle, TimeSpan.FromSeconds(10))
                .Should().BeTrue("the app must keep receiving after a reset\n" + session.DumpState());

            // The controller is ready again: the operator can start over. The button is enabled by the
            // command, and an async command disables itself while it runs — so what has to come back is
            // the *command*, not just the job state. If the runner never released it after the reset, the
            // cycle-start button would stay dead and the operator could not start again at all.
            session.Ui.WaitFor(() => session.Job.StartJobCommand.CanExecute(null),
                    TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the reset must release the start command\n{session.DumpState()}");
            // What the operator can press is the *button*: the command's own gate (CanCycleStart) is
            // what enables it, and that is the gate that has to come back.
            session.Ui.WaitFor(
                    () => session.Ui.Find("job.button.cycleStart") is System.Windows.Controls.Control
                          { IsEnabled: true },
                    TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the cycle-start button must come back after a reset\n" +
                                 session.DumpState());

            session.Ui.Invoke("job.button.cycleStart");

            session.Ui.WaitFor(() => session.Job.State == JobState.Running, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the job must be startable again after a reset\n{session.DumpState()}");

            session.Job.StopJobCommand.Execute(null);

            session.Ui.WaitFor(() => session.Job.State == JobState.Idle, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the job must stop\n{session.DumpState()}");

            Output.WriteLine($"after reset: state={session.Job.State}, controller={session.Status.State}");
        });

    private static string Write(UiArtifacts artifacts, string[] lines)
    {
        string path = Path.Combine(artifacts.Root, "program.nc");
        File.WriteAllLines(path, lines);
        return path;
    }

    /// <summary>
    /// A program that keeps the sender waiting: the simulator acknowledges a move when its planner takes
    /// it, and holds fifteen, so long cuts leave the sender parked on an acknowledgement while the
    /// machine works through them. Resetting in that window is what the scenario is about.
    /// </summary>
    private static string WriteSlowProgram(UiArtifacts artifacts)
    {
        var lines = new List<string> { "G21", "G90", "G0 X0 Y0" };

        for (int i = 0; i < 30; i++)
            lines.Add(i % 2 == 0 ? "G1 X250 F60" : "G1 X0 F60");

        lines.Add("M2");

        return Write(artifacts, [.. lines]);
    }
}
