using System.Numerics;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins the mouse map: which button drags what, how the wheel is counted, and which way a drag
/// moves the camera. The WPF control is only the adapter that turns pointer events into these
/// calls, so the map is checked here as numbers — a gesture that quietly does nothing, or turns the
/// part the wrong way, is not something a screenshot can show.
/// </summary>
public class ViewerNavigationTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    [Theory]
    [InlineData(ViewerButton.Left, ViewerDrag.Pan)]
    [InlineData(ViewerButton.Right, ViewerDrag.Rotate)]
    [InlineData(ViewerButton.Middle, ViewerDrag.Rotate)]
    public void DragFor_IsThePlainMap(ViewerButton button, ViewerDrag expected) =>
        ViewerNavigation.DragFor(button).Should().Be(expected);

    [Theory]
    [InlineData(120, 1d)]
    [InlineData(-240, -2d)]
    [InlineData(30, 0.25d)]
    [InlineData(0, 0d)]
    public void WheelNotches_ConvertsTheEventDeltaToNotches(int delta, double expected) =>
        ViewerNavigation.WheelNotches(delta).Should().Be(expected);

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

    /// <summary>
    /// The rotation is the one a CAD viewer is known for: the part follows the pointer, and an orbit
    /// from a standard view leaves that view behind.
    /// </summary>
    [Fact]
    public void Apply_Rotate_SwingsThePartWithThePointer()
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);   // looking straight down, so "front" is screen-down

        Vector3 front = camera.Target + new Vector3(0f, -12f, 0f);

        camera.Project(front, Viewport, out Vector2 before, out _).Should().BeTrue();

        ViewerNavigation.Apply(camera, ViewerDrag.Rotate, 40d, 0d, Viewport);

        camera.Project(front, Viewport, out Vector2 after, out _).Should().BeTrue();
        after.X.Should().BeGreaterThan(before.X,
            "dragging right must swing the part to the right, with the pointer");
        camera.ViewMode.Should().Be(ViewerCamera.Mode3D,
            "an orbit is a request to look from somewhere else, so the plane view is left behind");
    }

    /// <summary>
    /// The other half of the rotation's feel: dragging down tips the part's top towards the viewer,
    /// down the screen, instead of pushing it away — the part follows the pointer on both axes.
    /// </summary>
    [Fact]
    public void Apply_Rotate_TipsThePartTheWayThePointerGoes()
    {
        var camera = new ViewerCamera();
        camera.Orbit(0d, -200d);   // off the pole first: straight down there is no tilt to add

        Vector3 top = camera.Target + new Vector3(0f, 0f, 10f);

        camera.Project(top, Viewport, out Vector2 before, out _).Should().BeTrue();

        ViewerNavigation.Apply(camera, ViewerDrag.Rotate, 0d, 40d, Viewport);   // drag down

        camera.Project(top, Viewport, out Vector2 after, out _).Should().BeTrue();
        after.Y.Should().BeGreaterThan(before.Y,
            "dragging down must bring the top of the part down the screen with the pointer");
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

    /// <summary>
    /// What a left click on the path asks for. Asking for a line wins over the measurement — an operator who
    /// holds Ctrl is naming where to read the program, not a point of the part — and a plain click asks for
    /// nothing while the measurement tool is off, so a viewer with the tool off stays read-only.
    /// </summary>
    [Theory]
    [InlineData(false, 1, true, ViewerClick.Measure)]
    [InlineData(false, 1, false, ViewerClick.None)]
    [InlineData(true, 1, true, ViewerClick.PickLine)]
    [InlineData(true, 1, false, ViewerClick.PickLine)]
    [InlineData(false, 2, true, ViewerClick.PickLine)]
    [InlineData(false, 2, false, ViewerClick.PickLine)]
    [InlineData(true, 2, true, ViewerClick.PickLine)]
    public void ClickFor_IsThePlainMap(bool control, int clicks, bool measuring, ViewerClick expected) =>
        ViewerNavigation.ClickFor(control, clicks, measuring).Should().Be(expected);
}
