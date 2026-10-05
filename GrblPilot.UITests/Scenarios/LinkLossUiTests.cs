/*
 * LinkLossUiTests.cs - part of GrblPilot UI tests
 *
 * The requirement this pins: whether the controller breaks down, the cable comes out or the link merely
 * crawls, the UI must not stop working. Before the link watchdog, a job whose controller went quiet
 * waited for ever with nothing on screen to say so — the operator saw a dead app, and their next click
 * killed the job with a soft reset (docs/project-status.md §3.9).
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows.Controls;
using GrblPilot.Core.Job;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// A link that goes quiet while a job is in flight. This one waits on real seconds, because the 10 s
/// warning is the contract — the watchdog is what turns "no answer" into something the operator sees.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class LinkLossUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    private static readonly string[] Program =
    [
        "G21",
        "G1 X1 F100",
        "G1 X2",
        "G1 X3",
        "G1 X4",
        "M2",
    ];

    [Fact]
    public void AControllerThatStopsAnswering_IsShown_AndTheUiKeepsRunning() =>
        RunScenario("link-controller-goes-quiet", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            string path = WriteProgram(artifacts, Program);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the program must load first\n{session.DumpState()}");

            session.Job.StartJobCommand.Execute(null);
            session.Ui.WaitFor(() => session.Job.State == JobState.Running, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the job must be in flight: the watchdog only watches while the sender " +
                                 $"is waiting\n{session.DumpState()}");

            // The cable comes out: the controller never says another word.
            simulator.DropConnection();

            // ① The operator is told — the watchdog warns after ten seconds of silence.
            session.Ui.WaitFor(() => session.Job.IsControllerSilent, TimeSpan.FromSeconds(20))
                .Should().BeTrue($"a controller that stops answering has to be visible\n{session.DumpState()}");

            // ② The status bar really draws it — the rendered block, not just the view model.
            var warning = session.Ui.Require<TextBlock>("status.text.controllerSilence");
            warning.Text.Should().Be(session.Job.ControllerSilenceText);
            warning.IsVisible.Should().BeTrue($"the status bar must show \"{warning.Text}\"");

            session.Ui.Capture(artifacts.ScreenPath);

            // ③ The UI still answers. Every wait above pumped the dispatcher, so reaching this point
            //    already proves the UI thread is not stuck on the dead link — and the stop button still
            //    has to take the job to a defined state.
            session.Job.StopJobCommand.Execute(null);

            session.Ui.WaitFor(() => session.Job.State is JobState.Idle or JobState.Error,
                    TimeSpan.FromSeconds(15))
                .Should().BeTrue($"the operator must still be able to stop a job with a dead link\n" +
                                 session.DumpState());

            Output.WriteLine($"silence text: '{warning.Text}', job state: {session.Job.State}");
        });

    private static string WriteProgram(UiArtifacts artifacts, string[] lines)
    {
        string path = Path.Combine(artifacts.Root, "link-loss.nc");
        File.WriteAllLines(path, lines);
        return path;
    }
}
