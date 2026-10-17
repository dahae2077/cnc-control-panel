/*
 * LinePickUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: asking the 3D pane for the line under the pointer moves the program listing to it, and a line
 * the program does not have moves nothing.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Numerics;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.App.Controls;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The pane and the listing in the real shell: the viewer names the program line under a point of the path,
/// and the listing is what moves to it — the shell is the only thing that knows both of them.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class LinePickUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    private static readonly string[] Program =
    [
        "G21",
        "G0 X0 Y0",
        "G1 X10 Y0 F300",
        "G1 X10 Y10",
        "G1 X0 Y10",
        "M2",
    ];

    [Fact]
    public void AskingForTheLineUnderThePointer_MovesTheListingToIt() =>
        RunScenario("viewer-line-pick", (session, artifacts) =>
        {
            var viewer = session.Main.GCodeViewer!;
            var listing = session.Main.GCodeList!;

            string path = Path.Combine(artifacts.Root, "viewer-line-pick.nc");
            File.WriteAllLines(path, Program);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => viewer.HasToolpath, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

            session.Ui.PumpFor(TimeSpan.FromSeconds(1));

            listing.Blocks.Should().HaveCount(Program.Length, "the listing mirrors the loaded program");

            // The top view, so a point of the path stands for one screen position (see the measurement
            // scenario for the same reason).
            viewer.SetViewModeCommand.Execute(ViewerCamera.ModeXY);

            var canvas = session.Ui.Require<ToolpathCanvas>("viewer.canvas");
            var viewport = new ViewportSize(canvas.RenderSize.Width, canvas.RenderSize.Height);

            // The middle of the move on line 4: the right edge of the square, from (10, 0) up to (10, 10).
            viewer.Camera.Project(new Vector3(10f, 5f, 0f), viewport, out Vector2 onThePath, out _)
                .Should().BeTrue($"the point must be inside the pane ({canvas.RenderSize.Width:F0}" +
                                 $"x{canvas.RenderSize.Height:F0})");

            viewer.Measure.PickLine(onThePath);

            listing.SelectedBlock.Should().NotBeNull(
                $"the viewer named the line under the pointer ({session.DumpState()})");
            listing.SelectedBlock!.LineNum.Should().Be(4u, "the move the pointer was put on is on line 4");

            // And back again: a line the operator selects by reading the program is what the path draws
            // emphasized — the shell carries the listing's own selection to the viewer.
            listing.SelectedBlock = listing.Blocks[4];

            viewer.Measure.HighlightedLine.Should().Be(5u,
                "the move of the selected line is what the path emphasizes");

            // A line the program does not have is not a line of it: nothing moves.
            uint before = listing.SelectedBlock.LineNum;
            listing.SelectLine(999u);
            listing.SelectedBlock!.LineNum.Should().Be(before);

            session.Ui.Capture(artifacts.ScreenPath);
            Output.WriteLine($"line pick: selected line {listing.SelectedBlock.LineNum}");
        });
}
