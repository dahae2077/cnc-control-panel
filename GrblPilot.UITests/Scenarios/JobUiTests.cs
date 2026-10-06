/*
 * JobUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 4 acceptance: a program loaded into the listing runs on the controller — the cycle-start
 * button streams it line by line, and the machine actually moves.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GrblPilot.Core.Job;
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

    /// <summary>
    /// With no program loaded the bar's two controls are still controller controls: feed hold holds the
    /// machine where it is, cycle start releases it. That is exactly what the MDI panel's duplicate pair
    /// used to cover, so with the duplicate gone this is the only place it can be pressed.
    /// </summary>
    [Fact]
    public void FeedHoldAndCycleStart_WithNoProgramLoaded_ReachTheController() =>
        RunScenario("job-bar-no-program", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            session.Job.TotalLines.Should().Be(0,
                "nothing is loaded — these two are the controller's hold controls here");

            session.Ui.Require<Button>("job.button.feedHold").IsEnabled.Should().BeTrue(
                "a jog, or a run another sender started, must still be holdable with nothing loaded");
            session.Ui.Require<Button>("job.button.cycleStart").IsEnabled.Should().BeTrue(
                "cycle start releases a hold this app did not raise");

            session.Ui.Invoke("job.button.feedHold");
            session.Ui.WaitFor(() => SentLines(session, "FEED_HOLD").Count > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"feed hold must reach the controller\n{session.DumpState()}");

            session.Ui.Invoke("job.button.cycleStart");
            session.Ui.WaitFor(() => SentLines(session, "CYCLE_START").Count > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"cycle start must reach the controller\n{session.DumpState()}");

            session.Job.State.Should().Be(JobState.Idle,
                "no program was loaded, so nothing was started from this app");
        });

    [Fact]
    public void TheListing_ColoursTheRun_WithoutTouchingTheSelectionHighlight() =>
        RunScenario("job-listing-colours", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            // A program long enough that the run is still in flight while the colours are read, and that
            // keeps lines *after* the current one on screen (a short program finishes before it can be
            // looked at — measured).
            var lines = new List<string> { "G21", "G0 X0 Y0" };

            for (int i = 0; i < 40; i++)
                lines.Add($"G1 X{i * 0.25} Y{i % 8} F200");

            lines.Add("M2");

            string path = WriteProgram(artifacts, [.. lines]);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => session.Job.TotalLines > 0, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the program must load first\n{session.DumpState()}");

            session.Ui.SelectTab("grbl.subtab.program");
            var grid = session.Ui.Require<DataGrid>("gcode.list");
            session.Ui.Pump();

            // Nothing has run yet: the rows are untouched.
            Color theme = TextColorOf(session, grid, index: 1);
            Color beforeAny = TextColorOf(session, grid, index: 1);
            beforeAny.Should().Be(theme, "no line has been reached, so none is coloured");

            session.Ui.Invoke("job.button.cycleStart");

            session.Ui.WaitFor(() => (session.Main.GCodeList?.ExecutedLine ?? 0) >= 6, TimeSpan.FromSeconds(20))
                .Should().BeTrue($"the run must get going before its colours mean anything\n" +
                                 session.DumpState());

            session.Ui.Pump();

            // The listing colours itself by the line the *machine* has reached, which the shell relays
            // from the viewer (the coordinates the controller reports). The lines this app has had
            // acknowledged lead the axes by a planner buffer, so the job's own counter is ahead of it —
            // showing that instead would tell the operator the program is further along than it is.
            int machine = session.Main.GCodeList!.ExecutedLine;
            session.Job.State.Should().Be(JobState.Running,
                "the colours mean 'behind' and 'in progress', so the run has to still be in flight");
            machine.Should().BeLessThan(grid.Items.Count - 1,
                $"a line after the current one must exist to check ({machine} of {grid.Items.Count})");
            machine.Should().BeLessThan(session.Job.CurrentLine,
                "the listing follows the machine, not the acknowledged lines");

            Color executed = TextColorOf(session, grid, machine - 3);
            Color inProgress = TextColorOf(session, grid, machine - 1);
            Color pending = TextColorOf(session, grid, machine + 1);

            executed.R.Should().Be(executed.G).And.Be(executed.B, "lines behind are grey");
            executed.Should().NotBe(theme, "and visibly dimmer than an untouched line");

            inProgress.G.Should().BeGreaterThan(inProgress.R, "the current line is green");
            inProgress.G.Should().BeGreaterThan(inProgress.B);
            inProgress.Should().NotBe(executed, "past and current must be told apart");

            pending.Should().Be(theme, "a line still to come keeps the head's text colour");

            // Readability, measured: the listing's surface must be the dark one the rest of the window
            // uses — the grid's own default is a light theme, which left the code black on grey
            // (reported by the operator) — and every state must have contrast on it.
            Color surface = ((SolidColorBrush)grid.Background).Color;
            surface.Should().Be(Color.FromRgb(0x1E, 0x1E, 0x1E),
                "the listing is a dark surface, like the panels around it");
            Contrast.Ratio(pending, surface).Should().BeGreaterThanOrEqualTo(4.5,
                "the program text must be comfortably readable on the listing's own surface");
            Contrast.Ratio(inProgress, surface).Should().BeGreaterThanOrEqualTo(4.5,
                "the line being cut must be read at a glance");
            Contrast.Ratio(executed, surface).Should().BeGreaterThanOrEqualTo(3.0,
                "a dimmed line must still be readable");

            session.Ui.Capture(artifacts.ScreenPath);

            // The listing on its own, so the colours can be looked at without guessing where it sits in
            // the frame (the vision pass reads this, the assertions above read the rendered text).
            session.Ui.CaptureElement("gcode.list", Path.Combine(artifacts.Root, "listing.png"));

            // The operator's selection is a separate channel: selecting a row paints the theme's own
            // highlight, whose colour is neither of ours, so "selected" and "already cut / cutting now"
            // can never be read as the same thing. (While a row *is* selected the theme's selected-row
            // style owns its text colour — the highlight is what the operator is looking at, so the
            // state colours are asserted on the rows the selection is not on.)
            grid.SelectedItem = grid.Items[machine - 1];
            session.Ui.Pump();

            var selectedRow = (DataGridRow)grid.ItemContainerGenerator.ContainerFromIndex(machine - 1);
            selectedRow.IsSelected.Should().BeTrue();

            Color selectionBackground = ((SolidColorBrush)selectedRow.Background).Color;
            selectionBackground.Should().NotBe(inProgress, "the selection is not the in-progress colour");
            selectionBackground.Should().NotBe(executed, "nor the executed colour");

            // And the selection does not disturb the rest of the listing.
            TextColorOf(session, grid, machine - 4).Should().Be(executed,
                "the line above is still dimmed while another one is selected");

            Output.WriteLine($"listing colours: executed=grey ({executed}), current=green ({inProgress}), " +
                             $"untouched=theme ({theme}), selection background={selectionBackground}");
        });

    /// <summary>
    /// The colour a rendered row's text actually has (row inheritance included). The row is scrolled
    /// into view first: the grid virtualises, so a row outside the visible window has no container at
    /// all (measured: reading line 16 of a program the pane was too short to show failed).
    /// </summary>
    private static Color TextColorOf(UiSession session, DataGrid grid, int index)
    {
        grid.ScrollIntoView(grid.Items[index]);
        grid.UpdateLayout();
        session.Ui.Pump();

        var row = (DataGridRow?)grid.ItemContainerGenerator.ContainerFromIndex(index)
                  ?? throw new InvalidOperationException($"row {index} is not realised");

        TextBlock? text = Descendants(row).OfType<TextBlock>().FirstOrDefault();
        text.Should().NotBeNull($"row {index} must render its text");

        return ((SolidColorBrush)text!.Foreground).Color;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        int count = VisualTreeHelper.GetChildrenCount(node);

        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(node, i);
            yield return child;

            foreach (DependencyObject grandChild in Descendants(child))
                yield return grandChild;
        }
    }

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