/*
 * ViewerMeasurementUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: with the measurement on, the point of the path under the pointer is named beside it and
 * drawn over the path — not under it, which is where the path is.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Numerics;
using System.Windows.Media;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.App.Controls;
using GrblPilot.App.Features.Viewer;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The measurement overlay in the real pane: a whole program loaded, the pointer put over a point of the
/// cut, and the pixels of the pane counted before and after.
/// </summary>
/// <remarks>
/// <para>
/// Input is never injected (AGENTS.md "UI 검증은 사용자 데스크톱을 침범하지 않는다"), so the pointer is
/// driven through the view model the canvas itself drives, and what is checked is that the readout
/// reaches the screen. The control's own handling of a click is the gesture map's, and that is pinned in
/// Core (<c>ViewerNavigationTests</c>) together with <c>viewer.check.measure</c> being wired.
/// </para>
/// <para>
/// The load is allowed to settle before the pointer is put anywhere. Building the toolpath runs off the
/// UI thread and lands on the dispatcher afterwards, and that landing replaces the snapshot — which
/// drops what the pointer had picked, by design, because those coordinates belong to the program that
/// was there before. A scenario that pointed between the two would be pinning the race rather than the
/// feature.
/// </para>
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class ViewerMeasurementUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    private static readonly Color DarkBackground = Color.FromRgb(0x1E, 0x1E, 0x1E);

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
    public void ThePointerReadoutAndTheMeasurement_AreDrawnOverThePath() =>
        RunScenario("viewer-measurement", (session, artifacts) =>
        {
            var viewModel = session.Main.GCodeViewer!;

            // Everything the canvas draws without a toolpath is off, so the two counts below differ by
            // the overlay and nothing else.
            Quiet(viewModel);
            viewModel.Config.ShowMeasurement = true;

            try
            {
                UiViewHost.OnInactiveWindow(session, new ToolpathView(), viewModel, ui =>
                {
                    var canvas = ui.Require<ToolpathCanvas>("viewer.canvas");

                    string path = Path.Combine(artifacts.Root, "viewer-measure.nc");
                    File.WriteAllLines(path, Program);
                    _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                    ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                        .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

                    // Let the toolpath land before anything is pointed at.
                    ui.PumpFor(TimeSpan.FromSeconds(1));

                    // Two points of the cut, in the pane's own pixels: the part's bottom-left corner and
                    // the middle of the bottom edge, 10 mm along it.
                    Vector2 theCorner = Screen(viewModel, canvas, new Vector3(0f, 0f, 0f));
                    Vector2 onThePath = Screen(viewModel, canvas, new Vector3(10f, 0f, 0f));

                    canvas.Refresh();
                    ui.Pump();

                    Color background = viewModel.Config.BlackBackground ? DarkBackground : Colors.WhiteSmoke;
                    int quiet = Pixels.CountNonBackground(canvas, background);

                    // The pointer is put on the cut through the same door the canvas uses, and the readout
                    // and the measurement are taken before another frame is pumped, so no frame can come
                    // between them and the answer to "was it taken".
                    viewModel.Measure.TrackPointer(onThePath);
                    viewModel.Measure.Hover.Should().NotBeNull(
                        $"the pointer must be on the cut ({Where(theCorner, onThePath, canvas)})");

                    viewModel.Measure.MarkMeasurementPoint(theCorner);
                    viewModel.Measure.MarkMeasurementPoint(onThePath);

                    viewModel.Measure.Measurement.Should().NotBeNull(
                        $"both points of the cut must be taken as a measurement " +
                        $"(option={viewModel.Config.ShowMeasurement}, " +
                        $"hover={(viewModel.Measure.Hover is null ? "none" : "set")}, {Where(theCorner, onThePath, canvas)})");

                    viewModel.Measure.Measurement!.Value.DistanceX.Should().BeApproximately(10d, 0.2d,
                        "the two points are 10 mm apart along the cut the pointer was put on");

                    canvas.Refresh();
                    ui.Pump();

                    int measured = Pixels.CountNonBackground(canvas, background);
                    measured.Should().BeGreaterThan(quiet,
                        $"the readout, the measured line and their markers are drawn over the path " +
                        $"(quiet={quiet}, measured={measured})");

                    ui.Capture(artifacts.ScreenPath);
                    Output.WriteLine($"viewer measurement: quiet={quiet} measured={measured}");
                });
            }
            finally
            {
                // The option is left as it was found: it is on the shared configuration, so a scenario
                // that kept it on would have every later one measuring the real pointer — which does move
                // over the pane, and would then repaint the viewer for it.
                viewModel.Config.ShowMeasurement = false;
            }
        });

    /// <summary>
    /// What the operator measures is listed under the pane, and each line carries the two actions that
    /// take that measurement — copy its numbers, or drop it. The mode the tool is in is a pair of radios
    /// that run a command.
    /// </summary>
    [Fact]
    public void WhatIsMeasured_IsListedWithItsOwnActions() =>
        RunScenario("viewer-measurement-list", (session, artifacts) =>
        {
            var viewModel = session.Main.GCodeViewer!;
            viewModel.Config.ShowMeasurement = true;

            try
            {
                UiViewHost.OnInactiveWindow(session, new ToolpathView(), viewModel, ui =>
                {
                    var canvas = ui.Require<ToolpathCanvas>("viewer.canvas");

                    string path = Path.Combine(artifacts.Root, "viewer-measure-list.nc");
                    File.WriteAllLines(path, Program);
                    _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                    ui.WaitFor(() => viewModel.HasToolpath, TimeSpan.FromSeconds(5))
                        .Should().BeTrue($"the viewer must build geometry from the loaded program\n{session.DumpState()}");

                    ui.PumpFor(TimeSpan.FromSeconds(1));

                    // The mode is the radios': clicking one runs the command that owns it (the shape the
                    // shell's radio audit asks for, since a two-way IsChecked would move the mode by itself).
                    ui.Invoke("viewer.measure.angle");
                    viewModel.Measure.MeasureMode.Should().Be(ViewerMeasureMode.Angle,
                        "the radio must run the command that owns the mode");

                    ui.Invoke("viewer.measure.distance");
                    viewModel.Measure.MeasureMode.Should().Be(ViewerMeasureMode.Distance);

                    ui.IsVisibleAndSized("viewer.measure.list").Should().BeFalse(
                        "the listing is only there while there is something to read");

                    Vector2 theCorner = Screen(viewModel, canvas, new Vector3(0f, 0f, 0f));
                    Vector2 onThePath = Screen(viewModel, canvas, new Vector3(10f, 0f, 0f));

                    canvas.Refresh();
                    ui.Pump();

                    viewModel.Measure.TrackPointer(onThePath);

                    viewModel.Measure.MarkMeasurementPoint(theCorner);
                    viewModel.Measure.MarkMeasurementPoint(onThePath);
                    ui.PumpFor(TimeSpan.FromMilliseconds(250));

                    viewModel.Measure.Measurements.Should().ContainSingle(
                        $"both points of the cut must be taken " +
                        $"(option={viewModel.Config.ShowMeasurement}, mode={viewModel.Measure.MeasureMode}, " +
                        $"hover={(viewModel.Measure.Hover is null ? "none" : "set")}, " +
                        $"pending={viewModel.Measure.Pending?.Points.Count.ToString() ?? "null"}, " +
                        $"segments={viewModel.SegmentCount}, toolpath={viewModel.HasToolpath}, " +
                        $"camera={viewModel.Camera.Distance:F1}/{viewModel.Camera.ViewMode}, " +
                        $"{Where(theCorner, onThePath, canvas)})");

                    ui.IsVisibleAndSized("viewer.measure.list").Should().BeTrue(
                        $"a measurement taken must be listed under the pane ({ui.Describe("viewer.measure.list")})");

                    ui.IsVisibleAndSized("viewer.measure.copy.1").Should().BeTrue(
                        "the line carries the two actions that take its measurement");
                    ui.IsVisibleAndSized("viewer.measure.delete.1").Should().BeTrue();
                    ui.IsVisibleAndSized("viewer.measure.clear").Should().BeTrue();

                    // The line's own delete really drops it, and the listing goes with it.
                    ui.Invoke("viewer.measure.delete.1");
                    ui.Pump();

                    viewModel.Measure.Measurements.Should().BeEmpty("the line deleted its own measurement");
                    ui.IsVisibleAndSized("viewer.measure.list").Should().BeFalse();

                    ui.Capture(artifacts.ScreenPath);
                });
            }
            finally
            {
                viewModel.Config.ShowMeasurement = false;
            }
        });

    /// <summary>What a failing assertion prints about where the pointer was put.</summary>
    private static string Where(Vector2 theCorner, Vector2 onThePath, ToolpathCanvas canvas) =>
        $"on the path at {theCorner.X:F1},{theCorner.Y:F1} and {onThePath.X:F1},{onThePath.Y:F1} " +
        $"in a pane of {canvas.RenderSize.Width:F0}x{canvas.RenderSize.Height:F0}";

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

    /// <summary>The screen position of a machine-coordinate point in the pane the canvas is showing.</summary>
    private static Vector2 Screen(UI.Features.Viewer.GCodeViewerViewModel viewModel, ToolpathCanvas canvas,
                                  Vector3 world)
    {
        viewModel.Camera.Project(world, new ViewportSize(canvas.RenderSize.Width, canvas.RenderSize.Height),
            out Vector2 screen, out _).Should().BeTrue($"the point {world} must be inside the pane");

        return screen;
    }
}
