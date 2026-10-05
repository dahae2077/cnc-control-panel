/*
 * ToolChangeUiTests.cs - part of GrblPilot UI tests
 *
 * A manual tool change (M6): the controller holds that line, the job bar tells the operator to change
 * the tool, and cycle start resumes the program. Before this the job sat on the M6 line until the
 * acknowledgement timeout and then died, with both cycle start and stop disabled
 * (docs/avalonia-app-review.md, finding D-6) — carried over from the Avalonia head's E2E suite before
 * that head was deleted.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>The two ways a tool change meets a running job: on its own, and while the link is busy.</summary>
public sealed class ToolChangeUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void AProgramWithAManualToolChange_ParksTheJob_ThenFinishes() =>
        RunScenario("manual-tool-change-parks-then-finishes", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // The app reads the firmware info and the settings right after connecting, and those
            // commands answer with "ok" too — a job started in the middle of that handshake has its
            // acknowledgements read from the settings traffic (finding D-7). Wait for the handshake,
            // like a user does.
            session.Ui.WaitFor(() => session.Main.Settings.Settings.Count > 0, TimeSpan.FromSeconds(10))
                .Should().BeTrue("the link must settle before a job starts\n" + session.DumpState());

            string path = Write(artifacts, ["G21", "G0 X0 Y0", "T1 M6", "G0 X5", "M2"]);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the program must load first\n{session.DumpState()}");

            var prompt = session.Ui.Require<TextBlock>("job.text.toolChangePrompt");
            prompt.IsVisible.Should().BeFalse("no tool change is pending yet");
            session.Ui.Require<Button>("job.button.cycleStart").IsEnabled.Should().BeTrue(
                "cycle start must be usable once a program is loaded");

            session.Ui.Invoke("job.button.cycleStart");

            session.Ui.WaitFor(() => session.Job.State == JobState.AwaitingToolChange,
                    TimeSpan.FromSeconds(20))
                .Should().BeTrue($"the controller must park the job at the tool change\n{session.DumpState()}");

            session.Status.GrblState.Should().Be(GrblStates.Tool,
                "the controller reports the Tool state while the change is pending");
            session.Ui.Pump();
            prompt.IsVisible.Should().BeTrue("the job bar must tell the operator to change the tool");
            session.Job.CanStop.Should().BeTrue("the operator must be able to abort the change");
            session.Ui.Require<Button>("job.button.cycleStart").IsEnabled.Should().BeTrue(
                "cycle start acknowledges the tool change, so it must still accept a press while the " +
                "run it started is parked");

            session.Ui.Capture(artifacts.ScreenPath);

            // The operator changed the tool and presses cycle start again: that acknowledges the change
            // to the controller, which releases the line it was holding.
            session.Ui.Invoke("job.button.cycleStart");

            session.Ui.WaitFor(() => session.Job.State == JobState.Completed, TimeSpan.FromSeconds(20))
                .Should().BeTrue($"cycle start must release the tool change and finish the program\n" +
                                 session.DumpState());

            session.Job.CurrentLine.Should().Be(5);
            session.Ui.Pump();
            prompt.IsVisible.Should().BeFalse("the prompt must go away once the job is done");
            session.Log.Lines.Should().Contain(line => line.Contains("TOOL_ACK"),
                "the app must acknowledge the tool change to the controller");

            Output.WriteLine($"tool change: finished at line {session.Job.CurrentLine}");
        });

    [Fact]
    public void CycleStartWhileTheSettingsHandshakeRuns_ParksTheJob_AndTheAppKeepsReceiving() =>
        RunScenario("cycle-start-during-settings-handshake", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // The DebugAutoConnect flow: connect, load a program and press cycle start, all while the app
            // is still reading the firmware info and the settings. This used to kill reception — the job
            // stopped mid-program (the settings answers read as its acknowledgements) and no status report
            // came through any more, so the window looked frozen (finding D-7).
            string path = WriteFixture(artifacts);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the program must load first\n{session.DumpState()}");

            session.Ui.Invoke("job.button.cycleStart");

            session.Ui.WaitFor(() => session.Job.State == JobState.AwaitingToolChange,
                    TimeSpan.FromSeconds(20))
                .Should().BeTrue($"the job must reach its tool change instead of stalling mid-program\n" +
                                 session.DumpState());

            session.Status.GrblState.Should().Be(GrblStates.Tool,
                "the status reports must still be getting through");

            session.Ui.Invoke("job.button.cycleStart");

            session.Ui.WaitFor(() => session.Job.CurrentLine > 12, TimeSpan.FromSeconds(30))
                .Should().BeTrue($"the program must carry on past the tool change\n{session.DumpState()}");

            session.Log.Lines.Should().Contain(line => line.Contains("TOOL_ACK"),
                "the app must acknowledge the tool change to the controller");

            // The fixture is not run to the end on purpose: the simulator answers each move only after
            // simulating its duration, and its face-milling passes take seconds each.
            session.Job.StopJobCommand.Execute(null);

            session.Ui.WaitFor(() => session.Job.State == JobState.Idle, TimeSpan.FromSeconds(15))
                .Should().BeTrue($"the job must stop\n{session.DumpState()}");
        });

    private static string Write(UiArtifacts artifacts, string[] lines)
    {
        string path = Path.Combine(artifacts.Root, "tool-change.nc");
        File.WriteAllLines(path, lines);
        return path;
    }

    /// <summary>The debug fixture: a real program with a tool change, the one DebugAutoConnect loads.</summary>
    private static string WriteFixture(UiArtifacts artifacts)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "test_gcode.nc");
        File.Exists(source).Should().BeTrue("test_gcode.nc must be deployed next to the test assembly");

        string path = Path.Combine(artifacts.Root, "handshake.nc");
        File.Copy(source, path, overwrite: true);
        return path;
    }
}
