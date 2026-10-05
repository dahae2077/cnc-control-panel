using System.Numerics;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins the mouse map: which button and modifier keys make which gesture, and how a frame of that
/// gesture moves the camera. The WPF control is only the adapter that turns pointer events into
/// these calls, so the map is checked here as numbers — a gesture that quietly does nothing is not
/// something a screenshot can show (docs/gcode-viewer-design.md §5).
/// </summary>
public class ViewerNavigationTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    [Theory]
    [InlineData(ViewerButton.Middle, false, false, ViewerDrag.Rotate)]
    [InlineData(ViewerButton.Middle, true, false, ViewerDrag.Pan)]
    [InlineData(ViewerButton.Middle, false, true, ViewerDrag.Zoom)]
    [InlineData(ViewerButton.Middle, true, true, ViewerDrag.Pan)]
    [InlineData(ViewerButton.Left, false, false, ViewerDrag.None)]
    [InlineData(ViewerButton.Left, true, false, ViewerDrag.None)]
    [InlineData(ViewerButton.Right, false, false, ViewerDrag.None)]
    [InlineData(ViewerButton.Right, false, true, ViewerDrag.None)]
    public void DragFor_FollowsTheCadMouseMap(ViewerButton button, bool control, bool shift,
                                              ViewerDrag expected) =>
        ViewerNavigation.DragFor(button, control, shift).Should().Be(expected);

    [Theory]
    [InlineData(120, 1d)]
    [InlineData(-240, -2d)]
    [InlineData(30, 0.25d)]
    [InlineData(0, 0d)]
    public void WheelNotches_ConvertsTheEventDeltaToNotches(int delta, double expected) =>
        ViewerNavigation.WheelNotches(delta).Should().Be(expected);

    [Fact]
    public void ZoomNotchesForDrag_ConvertsPixelsToNotches() =>
        ViewerNavigation.ZoomNotchesForDrag(2d * ViewerNavigation.DragZoomPixelsPerNotch)
            .Should().Be(2d);

    [Fact]
    public void Apply_Rotate_TurnsTheCameraAndLeavesAPlaneView()
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);

        ViewerNavigation.Apply(camera, ViewerDrag.Rotate, 40d, 0d, Viewport);

        camera.ViewMode.Should().Be(ViewerCamera.Mode3D,
            "an orbit is a request to look from somewhere else, so the plane view is left behind");
        camera.Yaw.Should().NotBe(0d, "the drag must turn the camera, not only unlock it");
    }

    [Fact]
    public void Apply_Pan_SlidesTheTargetAndKeepsTheOrientation()
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);
        Vector3 forward = camera.Forward;

        ViewerNavigation.Apply(camera, ViewerDrag.Pan, 25d, 0d, Viewport);

        camera.Forward.Should().Be(forward);
        camera.Target.X.Should().BeLessThan(0f,
            "dragging right moves the part right, so the camera moves left");
    }

    [Fact]
    public void Apply_Zoom_MovesTheCameraWithTheDragDirection()
    {
        var camera = new ViewerCamera();
        double start = camera.Distance;

        ViewerNavigation.Apply(camera, ViewerDrag.Zoom,
            ViewerNavigation.DragZoomPixelsPerNotch, 0d, Viewport);

        camera.Distance.Should().BeLessThan(start, "dragging right zooms in");

        ViewerNavigation.Apply(camera, ViewerDrag.Zoom,
            -2d * ViewerNavigation.DragZoomPixelsPerNotch, 0d, Viewport);

        camera.Distance.Should().BeApproximately(start * 1.1d, 1e-9,
            "dragging left zooms out by as many notches as the drag is worth");
    }

    [Fact]
    public void Apply_None_LeavesTheCameraAlone()
    {
        var camera = new ViewerCamera();
        Vector3 position = camera.Position;
        double distance = camera.Distance;

        ViewerNavigation.Apply(camera, ViewerDrag.None, 120d, -60d, Viewport);

        camera.Position.Should().Be(position);
        camera.Distance.Should().Be(distance);
    }

    [Fact]
    public void Apply_RejectsANullCamera() =>
        FluentActions.Invoking(() => ViewerNavigation.Apply(null!, ViewerDrag.Rotate, 1d, 1d, Viewport))
            .Should().Throw<ArgumentNullException>();
}
