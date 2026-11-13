/*
 * ViewerUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the toolpath canvas draws the loaded program, and the viewer toolbar is wired.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.App.Controls;
using GrblPilot.App.Features.Viewer;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The 3D pane. The pixel assertions here answer "was the path drawn at all" — whether it looks right
/// is what the vision pass on the saved PNG is for.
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

    /// <summary>
    /// The viewer paints in its own pane and nowhere else.
    /// </summary>
    /// <remarks>
    /// WPF does not clip an element to its layout bounds, so a viewer whose geometry does not fit the
    /// pane — the machine parked away from the program, or the operator zoomed in on a detail — painted
    /// over the toolbar above it and the program listing beside it (measured on a bare
    /// <c>FrameworkElement</c>: 51,600 pixels past its own bounds, all of them gone with
    /// <c>ClipToBounds = true</c>). The path here is zoomed past the pane on purpose, and it is the only
    /// thing drawn, so every pixel outside the canvas is a pixel that left the pane.
    /// </remarks>
    [Fact]
    public void EverythingTheViewerDraws_StaysInsideItsPane() =>
        RunScenario("viewer-clipping", (session, artifacts) =>
        {
            var viewModel = session.Main.GCodeViewer!;

            Quiet(viewModel);

            // The pane's own fill is pinned, so the pixels counted inside it are the path's: the
            // viewer configuration is persisted between runs and cannot be trusted.
            viewModel.Config.BlackBackground = false;

            string path = WriteProgram(artifacts, Program);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

            // A pane of its own on a plain white surface: what the canvas draws beyond its own
            // rectangle shows up as a pixel that is not the surface.
            var surface = new Grid { Background = Brushes.White };
            var canvas = new ToolpathCanvas
            {
                DataContext = viewModel,
                Width = 200d,
                Height = 150d,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };

            surface.Children.Add(canvas);

            UiViewHost.OnInactiveWindow(session, surface, ui =>
            {
                // Look closely at the middle of the bottom edge of the part (10, 0): the pane then
                // covers a millimetre or so of the path while the other twenty millimetres of it
                // reach far outside — the operator's "zoom in on a detail", and the case in which
                // the drawing left the pane.
                viewModel.Camera.SetView(new Vector3(10f, 0f, 2f), new Vector3(0f, 0f, -2f), Vector3.UnitY);
                canvas.Refresh();
                ui.Pump();

                Rect pane = canvas.TransformToAncestor(surface)
                    .TransformBounds(new Rect(new Point(0d, 0d), canvas.RenderSize));

                int drawn = Pixels.CountNonBackground(ui.Window, BackgroundOf(viewModel), pane);
                int outside = Pixels.CountNonBackgroundOutside(ui.Window, Colors.White, pane);

                drawn.Should().BeGreaterThan(100, "the piece of the path in the pane must be drawn");
                outside.Should().Be(0,
                    $"nothing the viewer draws may leave the pane (pane={pane}, outside={outside} pixels)");

                ui.Capture(artifacts.ScreenPath);
                Output.WriteLine($"viewer clipping: pane={pane}, drawn={drawn}, outside={outside}");
            }, 900d, 700d);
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
                        "viewer.check.measure",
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

    /// <summary>
    /// The viewer follows the application's theme through the real container: switching it hands the
    /// renderer the other palette, so the pane the path is drawn on and the colours that have to read on
    /// it both change.
    /// </summary>
    /// <remarks>
    /// The Application is process-wide, so the light theme would leak into whatever scenario runs next —
    /// the shipped one goes back at the end (see <c>LocalizationUiTests.theme-switch</c>, which pins the
    /// theme service's own effect on the shell).
    /// </remarks>
    [Fact]
    public void SwitchingTheme_HandsTheViewerTheOtherPalette() =>
        RunScenario("viewer-theme", (session, _) =>
        {
            var viewModel = session.Main.GCodeViewer!;
            var theme = session.Services.GetRequiredService<UI.Services.IThemeService>();

            theme.Apply(false);
            session.Ui.Pump();

            viewModel.Config.BlackBackground.Should().BeFalse(
                "an application switched to light draws its viewer light, without a restart");
            viewModel.Config.CutMotionColor.Should().Be(
                UI.Features.Viewer.GCodeViewerPalette.Light.CutMotion);
            viewModel.Config.RapidMotionColor.Should().Be(
                UI.Features.Viewer.GCodeViewerPalette.Light.RapidMotion);
            viewModel.Config.HighlightColor.Should().Be(
                UI.Features.Viewer.GCodeViewerPalette.Light.Highlight);

            theme.Apply(true);
            session.Ui.Pump();

            viewModel.Config.BlackBackground.Should().BeTrue();
            viewModel.Config.CutMotionColor.Should().Be(
                UI.Features.Viewer.GCodeViewerPalette.Dark.CutMotion);
            viewModel.Config.HighlightColor.Should().Be(
                UI.Features.Viewer.GCodeViewerPalette.Dark.Highlight);
        });

    /// <summary>
    /// The pane the operator actually has. The viewer lives in a tab of the shell, and panning and
    /// pointer zooming are the two gestures that need the camera to have been told how big the pane
    /// is — so a pane that was never laid out pans nowhere while its rotate works, which is exactly
    /// how it was found. Input is never injected, so this drives the pane the way the drag does and
    /// checks the camera it moved.
    /// </summary>
    [Fact]
    public void TheShellsViewerPane_PansAndZoomsWhereThePointerIs() =>
        RunScenario("viewer-pane-navigation", (session, artifacts) =>
        {
            var viewModel = session.Main.GCodeViewer!;

            // The real shell: the program tab is where the viewer pane lives.
            session.Ui.SelectTab("grbl.subtab.program");

            string path = WriteProgram(artifacts, Program);
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

            var canvas = session.Ui.Require<ToolpathCanvas>("viewer.canvas");

            canvas.RenderSize.Width.Should().BeGreaterThan(0d, "the pane must be on screen");
            canvas.RenderSize.Height.Should().BeGreaterThan(0d);

            // The canvas answers its own keys — Esc drops the measurement (see ToolpathCanvas.OnKeyDown).
            // A canvas that cannot take focus never sees them, so the picture would look right and the
            // key would do nothing.
            canvas.Focusable.Should().BeTrue("the canvas must be able to take the keys it handles");

            // Panning slides the camera: without a pane size to measure the drag against there is
            // nothing to move it by and the drag is a no-op.
            Vector3 target = viewModel.Camera.Target;

            viewModel.Navigate(ViewerDrag.Pan, 60d, 0d);

            viewModel.Camera.Target.Should().NotBe(target,
                "a pan of sixty pixels must slide the camera, not nothing");

            Vector3 panned = viewModel.Camera.Target;

            viewModel.Navigate(ViewerDrag.Pan, -60d, 0d);

            viewModel.Camera.Target.X.Should().BeApproximately(target.X, 1e-3f,
                "panning back must land where it started (panned was {0})", panned.X);

            // The wheel pivots on the pointer: zooming over a corner pulls the target out to it.
            double distance = viewModel.Camera.Distance;
            var corner = new Vector2((float)(canvas.RenderSize.Width - 5d), 5f);

            viewModel.ZoomAtPointer(1d, corner);

            viewModel.Camera.Distance.Should().BeLessThan(distance);
            viewModel.Camera.Target.Should().NotBe(target,
                "the wheel zooms about the pointer, so the target moves out to the corner");
        });

    /// <summary>
    /// The viewer follows the machine, not the acknowledgements. A controller acknowledges a block
    /// when it takes it into its planner — a whole short program at once — so a viewer driven by
    /// acknowledged lines is finished before the axes have moved. That is the defect this pins: the
    /// progress highlight and the tool marker follow the coordinates the controller reports.
    /// </summary>
    [Fact]
    public void TheProgress_FollowsTheMachineCoordinates_NotTheAcknowledgedLines() =>
        RunScenario("viewer-follows-machine", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            var viewModel = session.Main.GCodeViewer!;

            // Six 5 mm cuts at F300: a second of motion each. The whole program fits in the
            // controller's planner buffer, so every line is acknowledged almost immediately.
            var program = new List<string> { "G21", "G90", "G0 X0 Y0" };

            for (int i = 1; i <= 6; i++)
                program.Add($"G1 X{i * 5} F300");

            program.Add("M2");

            string path = WriteProgram(artifacts, program.ToArray());
            _ = session.Job.LoadFileCommand.ExecuteAsync(path);

            session.Ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

            int segments = viewModel.SegmentCount;
            segments.Should().BeGreaterThanOrEqualTo(6, "each cut is a segment of its own");

            session.Ui.Invoke("job.button.cycleStart");

            // The controller takes the lines faster than the axes move: from the sender's point of
            // view the program is done while the machine is still at the beginning of the path.
            session.Ui.WaitFor(() => session.Job.ProgressPercent >= 99.0, TimeSpan.FromSeconds(10))
                .Should().BeTrue($"the program must be streamed\n{session.DumpState()}");

            session.Status.MposX.Should().BeLessThan(24d,
                "the machine is still at the start of the program, so the ack count is not where it is");
            viewModel.ExecutedSegmentCount.Should().BeLessThan(segments,
                "acknowledged lines are not the machine's position — the highlight must not run ahead");

            // The program listing reads the same line, so it lags the sender's counter too: the
            // operator must not be told the program is further along than the machine is.
            session.Job.CurrentLine.Should().BeGreaterThan(session.Main.GCodeList!.ExecutedLine,
                $"the listing must show the machine's line, not the acknowledged line " +
                $"(acked={session.Job.CurrentLine}, machine={session.Main.GCodeList.ExecutedLine})");

            // …and the highlight catches up once the machine has actually got there.
            session.Ui.WaitFor(() => session.Status.MposX >= 24.9, TimeSpan.FromSeconds(20))
                .Should().BeTrue($"the machine must run the program to the end\n{session.DumpState()}");

            session.Ui.WaitFor(() => viewModel.ExecutedSegmentCount == segments, TimeSpan.FromSeconds(5))
                .Should().BeTrue("the highlight follows the machine to the end of the path " +
                                 $"(executed={viewModel.ExecutedSegmentCount}/{segments})");

            // The marker is the machine's position: never ahead of it, and on it once the machine
            // has stopped reporting new ones.
            viewModel.ToolMarker.X.Should().BeLessThanOrEqualTo(session.Status.MposX + 0.05d,
                $"the marker cannot run ahead of the reported position " +
                $"(marker={viewModel.ToolMarker.X:F3}, machine={session.Status.MposX:F3})");

            session.Ui.WaitFor(() => Math.Abs(viewModel.ToolMarker.X - session.Status.MposX) < 0.05d,
                    TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the marker settles on the reported machine position " +
                                 $"(marker={viewModel.ToolMarker.X:F3}, machine={session.Status.MposX:F3})");

            session.Ui.Capture(artifacts.ScreenPath);
            Output.WriteLine($"viewer followed the machine: segments={segments}, " +
                             $"executed={viewModel.ExecutedSegmentCount}, X={session.Status.MposX:F3}");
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
