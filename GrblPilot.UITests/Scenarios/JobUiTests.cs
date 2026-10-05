/*
 * JobUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 4 acceptance: a program loaded into the listing runs on the controller — the cycle-start
 * button streams it line by line, and the machine actually moves.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows.Controls;
using GrblPilot.UI.Features.Job;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The job path: the listing, the cycle-start button and the streaming that carries the program to the
/// controller. This is where "the button looked fine but nothing happened" (docs/project-status.md
/// §3.8) has to stay fixed.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class JobUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    private static readonly string[] Program =
    [
        "G21",
        "G0 X0 Y0",
        "G1 X5 Y0 F300",
        "G1 X5 Y5",
        "M2",
    ];

    [Fact]
    public void CycleStart_StreamsTheLoadedProgramToTheController() =>
        RunScenario("job-streaming", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            string path = WriteProgram(artifacts, Program);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the program must be loaded\n{session.DumpState()}");

            // The listing is what the operator reads: the loaded lines must be rendered.
            session.Ui.SelectTab("grbl.subtab.program");
            var grid = session.Ui.Require<DataGrid>("gcode.list");
            grid.Items.Count.Should().BeGreaterThanOrEqualTo(Program.Length - 1,
                "the listing shows the loaded blocks");

            session.Ui.Require<Button>("job.button.cycleStart").IsEnabled.Should().BeTrue(
                "cycle start must come alive once a program is loaded (the §3.8 defect)");

            session.Ui.Invoke("job.button.cycleStart");

            session.Ui.WaitFor(() => session.Status.MposX >= 4.9, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the machine must run the program\n{session.DumpState()}");

            session.Ui.WaitFor(() => session.Job.ProgressPercent >= 99.0, TimeSpan.FromSeconds(10))
                .Should().BeTrue("the job must run to the end");

            SentLines(session, "G1 X5").Should().NotBeEmpty(
                "the app streams the program line by line, not only when a hint is available");

            session.Ui.Capture(artifacts.ScreenPath);
            Output.WriteLine($"streamed program: {session.Job.TotalLines} line(s), " +
                             $"now X={session.Status.MposX:F3} Y={session.Status.MposY:F3}");
        });

    [Fact]
    public void TheListing_ShowsTheProgramBeforeItRuns() =>
        RunScenario("job-listing", (session, artifacts) =>
        {
            string path = WriteProgram(artifacts, Program);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue();

            session.Ui.SelectTab("grbl.subtab.program");

            session.Ui.IsVisibleAndSized("gcode.list").Should().BeTrue(
                "the listing is the program tab's main content");

            session.Main.GCodeList!.Blocks.Should().NotBeEmpty();
            session.Job.FileName.Should().EndWith(".nc");
        });

    private static string WriteProgram(UiArtifacts artifacts, string[] lines)
    {
        string path = Path.Combine(artifacts.Root, "job-program.nc");
        File.WriteAllLines(path, lines);
        return path;
    }

    /// <summary>Lines the controller received that contain <paramref name="needle"/>.</summary>
    private static List<string> SentLines(UiSession session, string needle) =>
        session.Log.Lines.Where(line => line.Contains(needle)).ToList();
}
