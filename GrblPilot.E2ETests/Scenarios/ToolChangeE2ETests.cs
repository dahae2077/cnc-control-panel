using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using GrblPilot.Core.Job;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// A program with a manual tool change (M6) parks: the controller holds that line, the job bar
/// tells the operator to change the tool, and cycle start resumes the program. Before this the
/// job sat on the M6 line until the acknowledgement timeout and then died, with both the cycle
/// start and stop buttons disabled (docs/avalonia-app-review.md, finding D-6).
/// </summary>
[Collection(E2ECollection.Name)]
public class ToolChangeE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    [AvaloniaFact]
    public void AProgramWithAManualToolChange_ParksTheJob_ThenFinishes()
    {
        RunScenario("manual-tool-change-parks-then-finishes", session =>
        {
            session.Connect(DefaultTimeout).Should().BeTrue(
                "the job needs a connection\n" + session.DumpState());
            session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                "the link must be live before starting\n" + session.DumpState());

            // The app reads the firmware info and the settings right after connecting. Those
            // commands answer with "ok" too, so a job started in the middle of that handshake has
            // its acknowledgements read from the settings traffic (see the D-7 observation in
            // docs/avalonia-app-review.md). Wait for the handshake, like a user does.
            E2EInput.WaitFor(() => session.Main.Settings.Settings.Count > 0, DefaultTimeout)
                .Should().BeTrue("the link must settle before a job starts\n" + session.DumpState());

            string path = Path.Combine(Path.GetTempPath(), $"grblpilot-toolchange-{Guid.NewGuid():N}.nc");
            File.WriteAllLines(path, ["G21", "G0 X0 Y0", "T1 M6", "G0 X5", "M2"]);

            try
            {
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);
                E2EInput.WaitFor(() => session.Job.TotalLines > 0, DefaultTimeout).Should().BeTrue(
                    "the program must load first\n" + session.DumpState());

                // The job bar's cycle start: the button the operator presses.
                Control start = session.Window.FindAll<Button>()
                    .First(b => ReferenceEquals(b.Command, session.Job.StartJobCommand));
                Control prompt = session.Window.FindAll<TextBlock>()
                    .Single(t => t.Text?.Contains('\u26A0') == true);

                prompt.IsVisible.Should().BeFalse("no tool change is pending yet");
                start.IsEnabled.Should().BeTrue(
                    "cycle start must be usable once a program is loaded");

                E2EInput.Click(session.Window, start);

                E2EInput.WaitFor(() => session.Job.State == JobState.AwaitingToolChange, DefaultTimeout)
                    .Should().BeTrue(
                        "the controller must park the job at the tool change\n" + session.DumpState());

                session.Status.GrblState.Should().Be(GrblPilot.Core.Grbl.GrblStates.Tool,
                    "the controller reports the Tool state while the change is pending");
                prompt.IsVisible.Should().BeTrue(
                    "the job bar must tell the operator to change the tool");
                session.Job.CanStop.Should().BeTrue("the operator must be able to abort the change");
                start.IsEffectivelyEnabled.Should().BeTrue(
                    "cycle start is the button that acknowledges the tool change, so it must still "
                    + "accept a click while the run it started is parked");

                // The operator changed the tool and presses cycle start again: that acknowledges the
                // change to the controller and releases the line it is holding back.
                E2EInput.Click(session.Window, start);

                E2EInput.WaitFor(() => session.Job.State == JobState.Completed, DefaultTimeout)
                    .Should().BeTrue(
                        "cycle start must release the tool change and run the program to the end\n"
                        + session.DumpState());

                session.Job.CurrentLine.Should().Be(5);
                prompt.IsVisible.Should().BeFalse("the prompt must go away once the job is done");
                session.Log.Contains("TOOL_ACK").Should().BeTrue(
                    "the app must acknowledge the tool change to the controller");
            }
            finally
            {
                File.Delete(path);
            }
        });
    }

    [AvaloniaFact]
    public void CycleStartWhileTheSettingsHandshakeRuns_ParksTheJob_AndTheAppKeepsReceiving()
    {
        RunScenario("cycle-start-during-settings-handshake", session =>
        {
            // The DebugAutoConnect flow: connect, load the fixture and press cycle start, all
            // while the app is still reading the firmware info and the settings. This used to
            // kill reception: the job stopped mid-program (the settings answers read as its
            // acknowledgements), no status report came through any more and the window looked
            // frozen. See docs/avalonia-app-review.md, finding D-7.
            session.Connect(DefaultTimeout).Should().BeTrue(
                "the job needs a connection\n" + session.DumpState());

            string path = Path.Combine(Path.GetTempPath(), $"grblpilot-handshake-{Guid.NewGuid():N}.nc");
            File.Copy(Path.Combine(AppContext.BaseDirectory, "test_gcode.nc"), path, true);

            try
            {
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);
                E2EInput.WaitFor(() => session.Job.TotalLines > 0, DefaultTimeout).Should().BeTrue(
                    "the program must load first\n" + session.DumpState());

                Control start = session.Window.FindAll<Button>()
                    .First(b => ReferenceEquals(b.Command, session.Job.StartJobCommand));

                E2EInput.Click(session.Window, start);

                E2EInput.WaitFor(() => session.Job.State == JobState.AwaitingToolChange, DefaultTimeout)
                    .Should().BeTrue(
                        "the job must reach its tool change instead of stalling mid-program\n"
                        + session.DumpState());

                session.Status.GrblState.Should().Be(GrblPilot.Core.Grbl.GrblStates.Tool,
                    "the status reports must still be getting through");

                // The operator changed the tool: cycle start acknowledges it to the controller,
                // which releases the line it was holding.
                E2EInput.Click(session.Window, start);

                E2EInput.WaitFor(() => session.Job.CurrentLine > 9, DefaultTimeout)
                    .Should().BeTrue(
                        "the program must carry on past the tool change\n" + session.DumpState());

                session.Log.Contains("TOOL_ACK").Should().BeTrue(
                    "the app must acknowledge the tool change to the controller");

                // Known limitation: the run does not always reach the end from here. The settings
                // handshake is still answering with "ok" while the job streams, and the streamer
                // reads those acknowledgements as its own lines' (docs/avalonia-app-review.md,
                // finding D-7). What this test pins is the freeze: the job reaches the tool change
                // and the reports keep coming, instead of stalling mid-program with a window that
                // never updates again.
                session.Status.GrblState.Should().BeOneOf(
                    GrblPilot.Core.Grbl.GrblStates.Run, GrblPilot.Core.Grbl.GrblStates.Idle,
                    GrblPilot.Core.Grbl.GrblStates.Tool);

                // Leave no run in flight: the scenario host is disposed at the end of this test.
                _ = session.Job.StopJobCommand.ExecuteAsync(null);
                E2EInput.WaitFor(() => session.Job.State == JobState.Idle, DefaultTimeout)
                    .Should().BeTrue("the job must stop\n" + session.DumpState());
            }
            finally
            {
                File.Delete(path);
            }
        });
    }
}
