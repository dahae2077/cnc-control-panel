/*
 * ViewerUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 5 acceptance: the toolpath canvas draws the loaded program, and the viewer toolbar is wired.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows.Media;
using GrblPilot.Wpf.App.Controls;
using GrblPilot.Wpf.App.Features.Viewer;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The 3D pane. The pixel assertions here answer "was the path drawn at all" — whether it looks right
/// is what the vision pass on the saved PNG is for (docs/wpf-migration-design.md §6.5).
/// </summary>
[Collection(UiCollection.Name)]
public sealed class ViewerUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>
    /// The canvas clears to this when the dark background is on (default).
    /// </summary>
    private static readonly Color DarkBackground = Color.FromRgb(0x1E, 0x1E, 0x1E);

    /// <summary>The background the canvas actually paints, so the count is measured against it.</summary>
    private static Color BackgroundOf(UI.Features.Viewer.GCodeViewerViewModel viewModel) =>
        viewModel.Config.BlackBackground ? DarkBackground : Colors.WhiteSmoke;

    private static readonly string[] Program =
    [
        "G21",
        "G0 X0 Y0",
        "G1 X20 Y0 F300",
        "G1 X20 Y15",
        "G1 X0 Y15",
        "G1 X0 Y0",
        "M2",
    ];

    [Fact]
    public void TheCanvas_DrawsThePath_AndDrawsNothingWithoutOne() =>
        RunScenario("viewer-pixels", (session, artifacts) =>
        {
            var viewModel = session.Main.GCodeViewer!;

            // Everything that draws without a path is off, so the count below is the path itself.
            Quiet(viewModel);

            UiViewHost.OnInactiveWindow(session, new ToolpathView(), viewModel, ui =>
            {
                var canvas = ui.Require<ToolpathCanvas>("viewer.canvas");
                Color background = BackgroundOf(viewModel);

                canvas.Refresh();
                ui.Pump();

                int empty = Pixels.CountNonBackground(canvas, background);
                empty.Should().BeLessThan(500,
                    "with no path loaded only the tool crosshair is drawn — not a program");

                // Load a program: the viewer builds its geometry from it.
                string path = WriteProgram(artifacts, Program);
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                    .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

                canvas.Refresh();
                ui.Pump();

                int drawn = Pixels.CountNonBackground(canvas, background);
                drawn.Should().BeGreaterThan(empty + 200,
                    $"the loaded path must be drawn (empty={empty}, drawn={drawn})");

                ui.Capture(artifacts.ScreenPath);
                Output.WriteLine($"viewer pixels: empty={empty} drawn={drawn}, " +
                                 $"segments={viewModel.SegmentCount}");
            });
        });

    [Fact]
    public void TheDecoratedView_DrawsTheGridAxesAndTheReadout() =>
        RunScenario("viewer-decorated", (session, artifacts) =>
        {
            var viewModel = session.Main.GCodeViewer!;

            // Set explicitly rather than trusting the saved configuration, which persists between runs.
            viewModel.Config.ShowGrid = true;
            viewModel.Config.ShowAxes = true;
            viewModel.Config.ShowBoundingBox = true;
            viewModel.Config.ShowCoordinateSystem = true;
            viewModel.Config.ShowViewCube = true;
            viewModel.Config.ShowTextOverlay = true;
            viewModel.Config.RenderExecuted = true;

            UiViewHost.OnInactiveWindow(session, new ToolpathView(), viewModel, ui =>
            {
                var canvas = ui.Require<ToolpathCanvas>("viewer.canvas");
                Color background = BackgroundOf(viewModel);

                string path = WriteProgram(artifacts, Program);
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                    .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

                canvas.Refresh();
                ui.Pump();

                int pixels = Pixels.CountNonBackground(canvas, background);
                pixels.Should().BeGreaterThan(2000,
                    $"the grid, axes, cube and readout are drawn over the path (pixels={pixels})");

                ui.Capture(artifacts.ScreenPath);
                Output.WriteLine($"decorated viewer pixels: {pixels}");
            });
        });

    [Fact]
    public void TheViewerToolbar_IsWired() =>
        RunScenario("viewer-toolbar", (session, _) =>
        {
            UiViewHost.OnInactiveWindow(session, new ToolpathView(), session.Main.GCodeViewer!,
                ui =>
                {
                    foreach (string id in new[]
                    {
                        "viewer.canvas", "viewer.button.fit", "viewer.button.save",
                        "viewer.button.view.3d", "viewer.button.view.xy", "viewer.button.view.xz",
                        "viewer.button.view.yz", "viewer.check.grid", "viewer.check.axes",
                        "viewer.check.tool", "viewer.check.executed", "viewer.check.overlay",
                    })
                    {
                        ui.IsVisibleAndSized(id).Should().BeTrue($"'{id}' must be on screen");
                    }

                    // The view buttons ask the camera for a named view; XY is the one whose effect is
                    // checkable without pixels (it locks the plane).
                    ui.Invoke("viewer.button.view.xy");

                    session.Main.GCodeViewer!.Camera.IsPlaneLocked.Should().BeTrue(
                        "the XY button must lock the camera to the XY plane");
                });
        });

    /// <summary>Turns off everything the canvas draws without a toolpath.</summary>
    private static void Quiet(UI.Features.Viewer.GCodeViewerViewModel viewModel)
    {
        viewModel.Config.ShowGrid = false;
        viewModel.Config.ShowAxes = false;
        viewModel.Config.ShowBoundingBox = false;
        viewModel.Config.ShowWorkEnvelope = false;
        viewModel.Config.ShowCoordinateSystem = false;
        viewModel.Config.ShowViewCube = false;
        viewModel.Config.ShowTextOverlay = false;
        viewModel.Config.RenderExecuted = false;
        viewModel.Config.ToolVisualizer = 0;
    }

    private static string WriteProgram(UiArtifacts artifacts, string[] lines)
    {
        string path = Path.Combine(artifacts.Root, "viewer-program.nc");
        File.WriteAllLines(path, lines);
        return path;
    }
}
