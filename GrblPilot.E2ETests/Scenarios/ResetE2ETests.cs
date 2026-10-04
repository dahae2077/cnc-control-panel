using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// The controller's reset ends whatever the program was doing, and the sender has to agree: a job
/// that kept streaming after a reset sat on a line nobody would ever acknowledge.
/// </summary>
[Collection(E2ECollection.Name)]
public class ResetE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    /// <summary>
    /// A program that keeps the sender waiting: the simulator acknowledges a move when its planner
    /// takes it (§6.2) and holds fifteen of them, so long cuts leave the sender parked on an
    /// acknowledgement while the machine works through them.
    /// </summary>
    private static string WriteSlowProgram()
    {
        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-reset-{Guid.NewGuid():N}.nc");

        var lines = new List<string> { "G21", "G90", "G0 X0 Y0" };

        // More moves than the simulator's planner holds (fifteen), so the sender ends up waiting.
        for (int i = 0; i < 30; i++)
            lines.Add(i % 2 == 0 ? "G1 X250 F60" : "G1 X0 F60");

        lines.Add("M2");

        File.WriteAllLines(path, lines);

        return path;
    }

    [AvaloniaFact]
    public void ResetWhileAJobRuns_StopsTheJob_AndTheAppKeepsWorking()
    {
        RunScenario("reset-stops-the-job", session =>
        {
            string path = WriteSlowProgram();

            try
            {
                session.Connect(DefaultTimeout).Should().BeTrue(
                    "the job needs a connection\n" + session.DumpState());
                session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                    "the link must be live before the job starts\n" + session.DumpState());

                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                E2EInput.WaitFor(() => session.Job.TotalLines > 0, DefaultTimeout)
                    .Should().BeTrue("the program must load first\n" + session.DumpState());

                Control start = session.Window.FindAll<Button>()
                    .First(b => ReferenceEquals(b.Command, session.Job.StartJobCommand));

                E2EInput.Click(session.Window, start);

                E2EInput.WaitFor(() => session.Job.State == JobState.Running, DefaultTimeout)
                    .Should().BeTrue("the job must start\n" + session.DumpState());

                Control reset = session.Window.FindAll<Button>()
                    .First(b => ReferenceEquals(b.Command, session.Status.SoftResetCommand));

                E2EInput.Click(session.Window, reset);

                E2EInput.WaitFor(
                    () => session.Job.State is JobState.Idle or JobState.Error, DefaultTimeout)
                    .Should().BeTrue(
                        "a reset ends the program, so the job must stop instead of waiting for an "
                        + "acknowledgement that can never come\n" + session.DumpState());

                session.Log.Contains("RESET").Should().BeTrue(
                    "the reset must have reached the controller");

                E2EInput.WaitFor(() => session.Status.GrblState == GrblStates.Idle, DefaultTimeout)
                    .Should().BeTrue(
                        "the app must keep receiving after a reset\n" + session.DumpState());

                // The controller is ready again: the operator can start over.
                E2EInput.Click(session.Window, start);

                E2EInput.WaitFor(() => session.Job.State == JobState.Running, DefaultTimeout)
                    .Should().BeTrue(
                        "the job must be startable again after a reset\n" + session.DumpState());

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
