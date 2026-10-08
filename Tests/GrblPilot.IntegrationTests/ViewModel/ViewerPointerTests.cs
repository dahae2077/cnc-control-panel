using System.Numerics;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins what the viewer's pointer does on its own: the point of the path it names, the two-point
/// measurement built out of marks, and that both are dropped when the option that put them there is
/// switched off or the object is disposed.
/// </summary>
public class ViewerPointerTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    private static ViewerPointer Create(out GCodeViewerConfig config)
    {
        config = new GCodeViewerConfig();
        return new ViewerPointer(config);
    }

    /// <summary>Two cutting moves along X, framed in the pane and locked to the top view.</summary>
    private static ToolpathGeometry Path() => ViewerGeometryFixture.AlongX(-5d, 5d, 15d);

    private static ViewerCamera TopView(ToolpathGeometry geometry)
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);
        camera.FitToBox(geometry.Bounds, Viewport);

        return camera;
    }

    private static Vector2 Screen(ViewerCamera camera, Vector3 world)
    {
        camera.Project(world, Viewport, out Vector2 screen, out _).Should().BeTrue();
        return screen;
    }

    [Fact]
    public void Tracking_NamesThePointOfThePathUnderThePointer()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Track(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));

        pointer.Hover.Should().NotBeNull("the pointer is on the first cut");
        pointer.Hover!.Value.Position.X.Should().BeApproximately(0d, 0.05d);
        pointer.Hover.Value.MoveType.Should().Be(ToolpathMoveType.Cut);
        pointer.Hover.Value.LineNumber.Should().Be(geometry.LineNumbers[0]);
    }

    [Fact]
    public void Tracking_IsNothingWhenThePointerIsAwayFromThePath()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();

        pointer.Track(geometry, TopView(geometry), Viewport, new Vector2(5f, 5f));

        pointer.Hover.Should().BeNull("a reading has to be of the path, not of the pane");
    }

    [Fact]
    public void Tracking_IsNothingWithoutAViewport()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();

        pointer.Track(geometry, TopView(geometry), new ViewportSize(0d, 0d), new Vector2(400f, 300f));

        pointer.Hover.Should().BeNull("nothing has said how big the pane is, so nothing can be projected");
    }

    [Fact]
    public void Leaving_DropsThePointUnderThePointer()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);
        pointer.Track(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));

        pointer.Leave();

        pointer.Hover.Should().BeNull();
    }

    [Fact]
    public void Marking_TakesTheAnchorAndThenClosesOnTheSecondPoint()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));

        pointer.Measurement.Should().NotBeNull();
        pointer.Measurement!.Value.IsComplete.Should().BeFalse(
            "the first point is an anchor to measure everything else against, not half a measurement");
        pointer.Measurement.Value.Start.X.Should().BeApproximately(0d, 0.05d);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(10f, 0f, 0f)));

        ViewerMeasurement measurement = pointer.Measurement!.Value;

        measurement.IsComplete.Should().BeTrue();
        measurement.DistanceX.Should().BeApproximately(10d, 0.1d);
        measurement.Distance.Should().BeApproximately(10d, 0.1d,
            "both points are on the same cut, so the straight line between them is the 10 mm along it");
    }

    [Fact]
    public void MarkingAgain_StartsANewMeasurementAtTheNewAnchor()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(-5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(10f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));

        pointer.Measurement!.Value.Start.X.Should().BeApproximately(0d, 0.05d);
        pointer.Measurement.Value.IsComplete.Should().BeFalse(
            "a third mark moves the anchor rather than leaving the last measurement up");
    }

    [Fact]
    public void MarkingOffThePath_IsIgnored()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();

        pointer.Mark(geometry, TopView(geometry), Viewport, new Vector2(5f, 5f));

        pointer.Measurement.Should().BeNull(
            "a screen position stands for a whole ray, so a point invented from one is not a measurement");
    }

    [Fact]
    public void MarkingWithoutAViewport_DoesNothing()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();

        pointer.Mark(geometry, TopView(geometry), new ViewportSize(0d, 0d), new Vector2(400f, 300f));

        pointer.Measurement.Should().BeNull();
    }

    [Fact]
    public void Clearing_DropsBothThePointAndTheMeasurement()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Track(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(10f, 0f, 0f)));

        pointer.Clear();

        pointer.Hover.Should().BeNull();
        pointer.Measurement.Should().BeNull();
    }

    [Fact]
    public void SwitchingTheOptionOff_DropsBoth()
    {
        ViewerPointer pointer = Create(out GCodeViewerConfig config);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        config.ShowMeasurement = true;
        pointer.Track(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));

        pointer.Hover.Should().NotBeNull();
        pointer.Measurement.Should().NotBeNull();

        config.ShowMeasurement = false;

        pointer.Hover.Should().BeNull("the mode that put them there is off");
        pointer.Measurement.Should().BeNull("points held by a mode that is off would come back with it");
    }

    [Fact]
    public void AfterDispose_TheOptionNoLongerDropsAnything()
    {
        ViewerPointer pointer = Create(out GCodeViewerConfig config);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        config.ShowMeasurement = true;
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(0f, 0f, 0f)));

        pointer.Dispose();
        config.ShowMeasurement = false;

        pointer.Measurement.Should().NotBeNull("the pointer has stopped following the viewer's options");
    }

    [Fact]
    public void AMeasurementThatIsClosed_StaysAndTheNextMarkStartsANewOne()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(-5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(5f, 0f, 0f)));

        pointer.Measurements.Should().ContainSingle("the distance it was taken for is what stays");
        pointer.Pending.Should().BeNull("the measurement is closed, so nothing is being taken");
        pointer.Measurement!.Value.DistanceX.Should().BeApproximately(10d, 0.1d);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(10f, 0f, 0f)));

        pointer.Measurements.Should().ContainSingle("the new one is not taken until its mode has the points");
        pointer.Pending.Should().NotBeNull();
        pointer.Pending!.Value.Start.X.Should().BeApproximately(10d, 0.05d);
    }

    [Fact]
    public void EveryMeasurementTaken_IsKeptBesideTheOnesBeforeIt()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(-5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(15f, 0f, 0f)));

        pointer.Measurements.Should().HaveCount(2);
        pointer.Measurement!.Value.Distance.Should().BeApproximately(
            pointer.Measurements[^1].Distance, 1e-9d, "the readout reads against the last one taken");
    }

    [Fact]
    public void RemovingOneMeasurement_LeavesTheOthers()
    {
        ViewerPointer pointer = Create(out _);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(-5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(15f, 0f, 0f)));

        ViewerMeasurement kept = pointer.Measurements[1];

        pointer.Remove(pointer.Measurements[0]).Should().BeTrue();
        pointer.Measurements.Should().ContainSingle().Which.Distance.Should().BeApproximately(kept.Distance, 1e-9d);
        pointer.Remove(kept).Should().BeTrue();
        pointer.Remove(kept).Should().BeFalse("a measurement that is not held cannot be removed twice");
    }

    [Fact]
    public void InAngleMode_TheThirdMarkClosesTheMeasurementOnTheAngle()
    {
        ViewerPointer pointer = Create(out GCodeViewerConfig config);
        config.MeasureMode = ViewerMeasureMode.Angle;

        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(-5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(5f, 0f, 0f)));

        pointer.Measurements.Should().BeEmpty("an angle is not taken until its third point is");

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(15f, 0f, 0f)));

        pointer.Measurements.Should().ContainSingle();
        pointer.Measurements[0].AngleDegrees.Should().BeApproximately(180d, 0.5d,
            "the path runs straight through the point picked in the middle");
    }

    [Fact]
    public void SwitchingTheMode_DropsTheMeasurementBeingTakenButKeepsTheTakenOnes()
    {
        ViewerPointer pointer = Create(out GCodeViewerConfig config);
        ToolpathGeometry geometry = Path();
        ViewerCamera camera = TopView(geometry);

        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(-5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(5f, 0f, 0f)));
        pointer.Mark(geometry, camera, Viewport, Screen(camera, new Vector3(5f, 0f, 0f)));

        pointer.Pending.Should().NotBeNull();

        config.MeasureMode = ViewerMeasureMode.Angle;

        pointer.Pending.Should().BeNull("the points picked for a distance are not half an angle");
        pointer.Measurements.Should().ContainSingle("a measurement already taken keeps its own shape");
        pointer.Measurement!.Value.Mode.Should().Be(ViewerMeasureMode.Distance);
    }
}
