using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// Loading and unloading a program must update both the progress readout and the program
/// listing. The listing used to be filled only by the drag-and-drop path, and nothing ever
/// set the total line count (docs/avalonia-app-review.md, findings D-1 and D-2).
/// </summary>
[Collection(E2ECollection.Name)]
public class ProgramListE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    private static string WriteFixture(params string[] lines)
    {
        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-e2e-{Guid.NewGuid():N}.nc");
        File.WriteAllLines(path, lines);
        return path;
    }

    [AvaloniaFact]
    public void LoadingAFile_FillsTheProgramListing_AndTheLineTotal()
    {
        RunScenario("load-file-fills-program-listing", session =>
        {
            string path = WriteFixture("G21", "G0 X0 Y0", "G1 Z-1 F100", "M2");
            try
            {
                // The File menu binds this command; the listing must follow it.
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                E2EInput.WaitFor(() => session.Job.TotalLines > 0, DefaultTimeout)
                    .Should().BeTrue("loading must publish the line total\n" + session.DumpState());

                session.Job.TotalLines.Should().Be(4);
                session.Job.FileName.Should().Be(Path.GetFileName(path));
                session.GCodeList.Blocks.Should().HaveCount(4);

                // Assert on what is rendered, not just on the ViewModel: an unthemed DataGrid
                // renders nothing at all (that is how the program listing was once invisible).
                E2EInput.WaitFor(() => session.Window.TextDump().Contains("G21"), DefaultTimeout)
                    .Should().BeTrue(
                        "the rendered listing must show the loaded program\n" + session.DumpState());
            }
            finally
            {
                File.Delete(path);
            }
        });
    }

    [AvaloniaFact]
    public void UnloadingAFile_ClearsTheListing_AndTheLineTotal()
    {
        RunScenario("unload-file-clears-listing", session =>
        {
            string path = WriteFixture("G21", "G0 X0 Y0");
            try
            {
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);
                E2EInput.WaitFor(() => session.Job.TotalLines > 0, DefaultTimeout).Should().BeTrue();

                session.Job.UnloadFileCommand.Execute(null);
                E2EInput.WaitFor(() => session.GCodeList.Blocks.Count == 0, DefaultTimeout)
                    .Should().BeTrue("unloading must drop the listing\n" + session.DumpState());

                session.Job.TotalLines.Should().Be(0);
                session.Job.FileName.Should().BeEmpty();
            }
            finally
            {
                File.Delete(path);
            }
        });
    }
}
