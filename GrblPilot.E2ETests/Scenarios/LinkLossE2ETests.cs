using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using FluentAssertions;
using GrblPilot.Core.Job;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// The requirement this pins: whether the controller breaks down, the cable comes out or the link
/// merely crawls, the UI must not stop working. Before the link watchdog, a job whose controller
/// went quiet waited for ever with nothing on screen to say so — the operator saw a dead app and
/// their next click killed the job with a soft reset.
/// </summary>
[Collection(E2ECollection.Name)]
public class LinkLossE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    [AvaloniaFact]
    public void AControllerThatStopsAnswering_IsShown_AndTheUiKeepsRunning()
    {
        RunScenario("controller-goes-quiet", session =>
        {
            session.Connect(DefaultTimeout).Should().BeTrue(
                "the link must be live before the cable comes out\n" + session.DumpState());
            session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                "the link must be live before the cable comes out\n" + session.DumpState());

            string path = Path.Combine(Path.GetTempPath(), $"grblpilot-linkloss-{Guid.NewGuid():N}.nc");
            File.WriteAllLines(path, ["G21", "G1 X1 F100", "G1 X2", "G1 X3", "G1 X4", "M2"]);

            try
            {
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);
                E2EInput.WaitFor(() => session.Job.TotalLines > 0, DefaultTimeout).Should().BeTrue(
                    "the program must load first\n" + session.DumpState());

                session.Job.StartJobCommand.Execute(null);
                E2EInput.WaitFor(() => session.Job.State == JobState.Running, DefaultTimeout).Should().BeTrue(
                    "the job must be in flight: the watchdog only watches while the sender is waiting\n"
                    + session.DumpState());

                // The cable comes out: the controller never says another word.
                session.Simulator.DropConnection();

                // ① The operator is told (the watchdog warns after 10 s of silence).
                E2EInput.WaitFor(() => session.Job.IsControllerSilent, TimeSpan.FromSeconds(20)).Should().BeTrue(
                    "a controller that stops answering has to be visible\n" + session.DumpState());

                // ② The status bar really draws it — the bound block, not just the view model.
                string expected = session.Job.ControllerSilenceText;
                Control? warning = session.Window.FindAll<TextBlock>().FirstOrDefault(t => t.Text == expected);

                warning.Should().NotBeNull($"the status bar must show \"{expected}\"");
                warning!.IsVisible.Should().BeTrue($"the status bar must show \"{expected}\"");

                // ③ The UI still answers. Every wait above pumps the dispatcher, so reaching this
                //    point already proves the UI thread is not stuck on the dead link — and the
                //    stop button still has to take the job to a defined state.
                session.Job.StopJobCommand.Execute(null);

                E2EInput.WaitFor(() => session.Job.State is JobState.Idle or JobState.Error,
                                 TimeSpan.FromSeconds(15)).Should().BeTrue(
                    "the operator must still be able to stop a job with a dead link\n" + session.DumpState());
            }
            finally
            {
                File.Delete(path);
            }
        });
    }
}
