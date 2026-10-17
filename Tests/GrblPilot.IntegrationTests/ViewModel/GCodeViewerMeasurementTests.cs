using System.Numerics;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Extensions;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins what the viewer makes of the pointer: the point of the path it names, the two-point measurement
/// built out of clicks, and that both are dropped as soon as they stop meaning anything — the option
/// switched off, or a new program loaded under them.
/// </summary>
public class GCodeViewerMeasurementTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    /// <summary>
    /// The Y the test's path is cut at. The approach rapid is taken well away from it on purpose: a top
    /// view projects everything onto the pane, so a rapid that ran along the cut would land exactly on
    /// the point being sampled and the sample would name the rapid instead.
    /// </summary>
    private const float CutY = -10f;

    private readonly ServiceProvider _provider;

    public GCodeViewerMeasurementTests() =>
        _provider = SharedComposition.Create().BuildServiceProvider();

    private GCodeViewerViewModel CreateViewModel() =>
        _provider.GetRequiredService<GCodeViewerViewModel>();

    /// <summary>
    /// A viewer showing one 30 mm cut, framed in its pane and locked to the top view, so a screen
    /// position stands for one point of the path.
    /// </summary>
    private GCodeViewerViewModel WithAPath()
    {
        var viewModel = CreateViewModel();

        viewModel.SetViewport(Viewport);
        viewModel.SetViewModeCommand.Execute(ViewerCamera.ModeXY);
        viewModel.RenderCommand.Execute(new[] { "G0 X-5 Y-10 Z5", "G1 X25 Y-10 Z5 F300" });

        return viewModel;
    }

    /// <summary>A point of the test's cut, at <paramref name="x"/> along it.</summary>
    private static Vector3 OnThePath(double x) => new((float)x, CutY, 5f);

    [Fact]
    public void TrackPointer_NamesThePointOfThePathUnderThePointer()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.TrackPointer(Screen(viewModel, OnThePath(10d)));

        viewModel.Measure.Hover.Should().NotBeNull("the pointer is on the cut");
        viewModel.Measure.Hover!.Value.Position.X.Should().BeApproximately(10d, 0.05d);
        viewModel.Measure.Hover.Value.Position.Z.Should().BeApproximately(5d, 0.05d);
        viewModel.Measure.Hover.Value.MoveType.Should().Be(ToolpathMoveType.Cut);
        viewModel.Measure.Hover.Value.LineNumber.Should().Be(viewModel.Geometry.LineNumbers[1]);
    }

    [Fact]
    public void TrackPointer_IsNothingWhenThePointerIsNotOverThePath()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.TrackPointer(new Vector2(5f, 5f));

        viewModel.Measure.Hover.Should().BeNull("a reading has to be of the path, not of the pane");
    }

    [Fact]
    public void EndHover_DropsThePointUnderThePointer()
    {
        GCodeViewerViewModel viewModel = WithAPath();
        viewModel.Measure.TrackPointer(Screen(viewModel, OnThePath(10d)));

        viewModel.Measure.EndHover();

        viewModel.Measure.Hover.Should().BeNull();
    }

    [Fact]
    public void TrackPointer_WithoutAViewport_IsNothing()
    {
        var viewModel = CreateViewModel();
        viewModel.RenderCommand.Execute(new[] { "G0 X-5 Y-10 Z5", "G1 X25 Y-10 Z5 F300" });

        viewModel.Measure.TrackPointer(new Vector2(400f, 300f));

        viewModel.Measure.Hover.Should().BeNull("nothing has said how big the pane is, so nothing can be projected");
    }

    [Fact]
    public void MarkMeasurementPoint_TakesTheAnchorAndThenClosesOnTheSecondPoint()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));

        viewModel.Measure.Measurement.Should().NotBeNull();
        viewModel.Measure.Measurement!.Value.IsComplete.Should().BeFalse(
            "the first point is an anchor to measure everything else against, not half a measurement");
        viewModel.Measure.Measurement.Value.Start.X.Should().BeApproximately(0d, 0.05d);

        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(20d)));

        ViewerMeasurement measurement = viewModel.Measure.Measurement!.Value;

        measurement.IsComplete.Should().BeTrue();
        measurement.DistanceX.Should().BeApproximately(20d, 0.1d);
        measurement.DistanceY.Should().BeApproximately(0d, 0.05d);
        measurement.Distance.Should().BeApproximately(20d, 0.1d,
            "both points are on the same cut, so the straight line between them is the 20 mm along it");
    }

    [Fact]
    public void MarkMeasurementPoint_Again_StartsANewMeasurementAtTheNewAnchor()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(20d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(10d)));

        viewModel.Measure.Measurement!.Value.Start.X.Should().BeApproximately(10d, 0.05d);
        viewModel.Measure.Measurement.Value.IsComplete.Should().BeFalse(
            "a third click moves the anchor rather than leaving the last measurement up");
    }

    [Fact]
    public void MarkMeasurementPoint_OffThePath_IsIgnored()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.MarkMeasurementPoint(new Vector2(5f, 5f));

        viewModel.Measure.Measurement.Should().BeNull(
            "a screen position stands for a whole ray, so a point invented from one is not a measurement");
    }

    [Fact]
    public void MarkMeasurementPoint_WithoutAViewport_DoesNothing()
    {
        var viewModel = CreateViewModel();
        viewModel.RenderCommand.Execute(new[] { "G0 X-5 Y-10 Z5", "G1 X25 Y-10 Z5 F300" });

        viewModel.Measure.MarkMeasurementPoint(new Vector2(400f, 300f));

        viewModel.Measure.Measurement.Should().BeNull();
    }

    [Fact]
    public void ClearMeasurement_DropsThePoints()
    {
        GCodeViewerViewModel viewModel = WithAPath();
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(20d)));

        viewModel.Measure.ClearMeasurementCommand.Execute(null);

        viewModel.Measure.Measurement.Should().BeNull();
    }

    [Fact]
    public void SwitchingTheOptionOff_DropsTheReadoutAndTheMeasurement()
    {
        GCodeViewerViewModel viewModel = WithAPath();
        viewModel.Config.ShowMeasurement = true;

        viewModel.Measure.TrackPointer(Screen(viewModel, OnThePath(10d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));

        viewModel.Measure.Hover.Should().NotBeNull();
        viewModel.Measure.Measurement.Should().NotBeNull();

        viewModel.Config.ShowMeasurement = false;

        viewModel.Measure.Hover.Should().BeNull("the mode that put them there is off");
        viewModel.Measure.Measurement.Should().BeNull("points held by a mode that is off would come back with it");
    }

    [Fact]
    public void ANewProgram_DropsWhatWasPickedOnTheOldOne()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.TrackPointer(Screen(viewModel, OnThePath(10d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));

        viewModel.RenderCommand.Execute(new[] { "G0 X0 Y0 Z0", "G1 X5 Y5 Z0 F300" });

        viewModel.Measure.Hover.Should().BeNull("the coordinates picked on the last program are not this one's");
        viewModel.Measure.Measurement.Should().BeNull();
    }

    [Fact]
    public void EachMeasurementTaken_IsKept()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(10d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(15d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(25d)));

        viewModel.Measure.Measurements.Should().HaveCount(2, "a closed measurement stays until it is deleted");
        viewModel.Measure.Measurements[0].Distance.Should().BeApproximately(10d, 0.1d);
        viewModel.Measure.Measurements[1].Distance.Should().BeApproximately(10d, 0.1d);
    }

    [Fact]
    public void TheAngleMode_IsSavedWithTheViewerOptions()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.SetMeasureAngleCommand.Execute(null);

        viewModel.Measure.MeasureMode.Should().Be(ViewerMeasureMode.Angle);
        viewModel.Measure.IsMeasureDistance.Should().BeFalse();
        _provider.GetRequiredService<IGCodeViewerConfig>().MeasureMode.Should().Be(ViewerMeasureMode.Angle,
            "the tool comes back the way the operator left it");

        viewModel.Measure.MeasureMode = ViewerMeasureMode.Distance;
        viewModel.Measure.IsMeasureAngle.Should().BeFalse("the radio buttons follow the mode whichever way it moved");
    }

    [Fact]
    public void EveryMeasurementTaken_ReadsAsItsOwnLine()
    {
        GCodeViewerViewModel viewModel = WithAPath();

        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(10d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(15d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(25d)));

        viewModel.Measure.CopyMeasurementsCommand.Execute(null);

        string copied = Clipboard().Text!;
        copied.Split(Environment.NewLine).Should().HaveCount(2);
        copied.Should().Contain("1. d 10.000").And.Contain("2. d 10.000");
    }

    /// <summary>The listing the pane shows: a numbered line per measurement, each with its own actions.</summary>
    [Fact]
    public void TheListing_NumbersEveryMeasurementTaken()
    {
        GCodeViewerViewModel viewModel = WithAPath();
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(10d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(15d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(25d)));

        viewModel.Measure.MeasurementRows.Should().HaveCount(2);
        viewModel.Measure.MeasurementRows[0].Number.Should().Be(1);
        viewModel.Measure.MeasurementRows[1].Number.Should().Be(2);
        viewModel.Measure.MeasurementRows[0].Text.Should().Be("d 10.000");
        viewModel.Measure.MeasurementRows[1].CopyAutomationId.Should().Be("viewer.measure.copy.2",
            "the ids carry the line's number, because the buttons repeat down the list");
        viewModel.Measure.MeasurementRows[1].DeleteAutomationId.Should().Be("viewer.measure.delete.2");
    }

    [Fact]
    public void CopyingOneMeasurement_NamesOnlyThatOne()
    {
        GCodeViewerViewModel viewModel = WithAPath();
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(10d)));

        viewModel.Measure.MeasurementRows[0].CopyCommand.Execute(null);

        Clipboard().Text.Should().Be("d 10.000");
    }

    [Fact]
    public void RemovingOneMeasurement_LeavesTheRestAndRenumbersThem()
    {
        GCodeViewerViewModel viewModel = WithAPath();
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(10d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(15d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(25d)));

        viewModel.Measure.MeasurementRows[0].DeleteCommand.Execute(null);

        viewModel.Measure.Measurements.Should().ContainSingle();
        viewModel.Measure.Measurements[0].Start.X.Should().BeApproximately(15d, 0.05d);
        viewModel.Measure.MeasurementRows.Should().ContainSingle().Which.Number.Should().Be(1,
            "the line that is left is the first one now that the one before it is gone");
        viewModel.Measure.MeasurementRows[0].DeleteAutomationId.Should().Be("viewer.measure.delete.1");
    }

    [Fact]
    public void ClearMeasurement_DropsEveryMeasurementAndTheOneBeingTaken()
    {
        GCodeViewerViewModel viewModel = WithAPath();
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(0d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(10d)));
        viewModel.Measure.MarkMeasurementPoint(Screen(viewModel, OnThePath(15d)));

        viewModel.Measure.ClearMeasurementCommand.Execute(null);

        viewModel.Measure.Measurements.Should().BeEmpty();
        viewModel.Measure.Measurement.Should().BeNull();
        viewModel.Measure.HasMeasurement.Should().BeFalse();
    }

    /// <summary>The clipboard the composition handed the viewer, so what a copy produced can be read.</summary>
    private GrblPilot.UI.Services.NullClipboardService Clipboard() =>
        (GrblPilot.UI.Services.NullClipboardService)
        _provider.GetRequiredService<GrblPilot.UI.Services.IClipboardService>();

    /// <summary>The screen position of a machine-coordinate point in the viewer's own view.</summary>
    private static Vector2 Screen(GCodeViewerViewModel viewModel, Vector3 world)
    {
        viewModel.Camera.Project(world, Viewport, out Vector2 screen, out _).Should().BeTrue();
        return screen;
    }
}
