/*
 * ViewerSliceUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the slice is driven from the pane's own toolbar — a box that switches it on, and the plane's
 * axis, position and kept side under it — and moving the plane really changes what is drawn.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Media;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.App.Controls;
using GrblPilot.App.Features.Viewer;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The slice in the real pane: a program with depth, the plane at the bottom of it and then at the top,
/// and the pane counted at each — with the plane's own row already on screen both times, so what changes
/// between the two counts is what the plane hides and not the pane's size.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class ViewerSliceUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    private static readonly Color DarkBackground = Color.FromRgb(0x1E, 0x1E, 0x1E);

    /// <summary>A part with depth: a cut on Z at −5, reached and left by moves that cross Z = 0.</summary>
    private static readonly string[] Program =
    [
        "G21",
        "G0 X0 Y0 Z5",
        "G1 X20 Y0 Z-5 F300",
        "G1 X0 Y0 Z-5",
        "G1 X0 Y0 Z5",
        "M2",
    ];

    [Fact]
    public void TheSlicePlane_IsDrivenFromTheToolbar() =>
        RunScenario("viewer-slice", (session, artifacts) =>
        {
            var viewModel = session.Main.GCodeViewer!;
            viewModel.Config.SliceEnabled = false;

            try
            {
                UiViewHost.OnInactiveWindow(session, new ToolpathView(), viewModel, ui =>
                {
                    var canvas = ui.Require<ToolpathCanvas>("viewer.canvas");

                    string path = Path.Combine(artifacts.Root, "viewer-slice.nc");
                    File.WriteAllLines(path, Program);
                    _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                    ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                        .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

                    ui.PumpFor(TimeSpan.FromSeconds(1));

                    // Off to begin with: the plane's row is not on screen at all.
                    ui.IsVisibleAndSized("viewer.slice.position").Should().BeFalse(
                        "the plane's controls are only there while the slice is on");

                    ui.SetChecked("viewer.slice.enabled", true);
                    ui.Pump();

                    viewModel.Slice.SliceEnabled.Should().BeTrue("the toolbar's box is what switches the slice on");
                    ui.IsVisibleAndSized("viewer.slice.axis").Should().BeTrue();
                    ui.IsVisibleAndSized("viewer.slice.position").Should().BeTrue();
                    ui.IsVisibleAndSized("viewer.slice.keep").Should().BeTrue();

                    // The range the slider works in is the loaded part's own, on the axis the plane cuts.
                    viewModel.Slice.SliceMinimum.Should().BeApproximately(-5d, 1e-6);
                    viewModel.Slice.SliceMaximum.Should().BeApproximately(5d, 1e-6);

                    // What the pane projects is what it draws, so the slice is pinned here against the real
                    // geometry and camera, at each end of the part's travel along Z.
                    int Projected(double plane)
                    {
                        var projection = new ToolpathProjection();

                        ToolpathProjector.Project(viewModel.Geometry, viewModel.Camera,
                            new ViewportSize(canvas.RenderSize.Width, canvas.RenderSize.Height), 0, projection,
                            slice: new ToolpathSlice(true, 2, plane, KeepAbove: true));

                        return projection.CutLength + projection.RapidLength + projection.RetractLength;
                    }

                    Projected(viewModel.Slice.SliceMinimum).Should().BeGreaterThan(
                        Projected(viewModel.Slice.SliceMaximum),
                        "the plane at the top of the part leaves less of the path than the plane at its bottom");

                    // And the pane really redraws: everything the canvas draws without a toolpath is off, so
                    // what the two counts below differ by is the path the plane takes away.
                    Quiet(viewModel);

                    Color background = viewModel.Config.BlackBackground ? DarkBackground : Colors.WhiteSmoke;

                    // The pane does not sit at the window's origin, and a visual rendered on its own carries
                    // its offset into the bitmap — so the pane is counted inside the window it was shown in,
                    // over its own rectangle (Support/Pixels.cs says the same from the other side). That
                    // window is the one the view was hosted in, not the shell's.
                    Rect region = canvas.TransformToAncestor(ui.Window).TransformBounds(
                        new Rect(0d, 0d, canvas.ActualWidth, canvas.ActualHeight));

                    int CountPixels()
                    {
                        canvas.Refresh();

                        // A large path is painted one slice a frame; the count is of the whole picture, so
                        // the frames it needs are all pumped before the pixels are read.
                        ui.PumpFor(TimeSpan.FromMilliseconds(400));
                        return Pixels.CountNonBackground(ui.Window, background, region);
                    }

                    // Keeping the part above the plane: at the bottom of the part nothing is hidden.
                    viewModel.Slice.SliceKeepAbove = true;
                    viewModel.Slice.SlicePosition = viewModel.Slice.SliceMinimum;
                    int whole = CountPixels();

                    viewModel.Slice.SlicePosition = viewModel.Slice.SliceMaximum;
                    int sliced = CountPixels();

                    sliced.Should().BeLessThan(whole,
                        $"the plane at the top of the part leaves less of the path drawn " +
                        $"(whole={whole}, sliced={sliced}, plane={viewModel.Slice.SlicePosition}, " +
                        $"min={viewModel.Slice.SliceMinimum}, max={viewModel.Slice.SliceMaximum})");

                    // An axis the part has no extent on still gets a range to move in — a slider whose ends
                    // meet cannot be moved at all.
                    viewModel.Slice.SliceAxis = 1;
                    viewModel.Slice.SliceMaximum.Should().BeGreaterThan(viewModel.Slice.SliceMinimum);

                    ui.Capture(artifacts.ScreenPath);
                    Output.WriteLine($"viewer slice: whole={whole} sliced={sliced}");
                });
            }
            finally
            {
                // The slice is on the shared configuration; a scenario that left it on would slice every
                // later one's picture.
                viewModel.Config.SliceEnabled = false;
            }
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
}
