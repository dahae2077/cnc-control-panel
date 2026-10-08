using System.Numerics;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins what the pointer picks out of a toolpath: the nearest point of the path on screen, the move and
/// the program line it belongs to, and that nothing is picked where the path is not.
/// </summary>
/// <remarks>
/// Every geometry here is placed so that the move being sampled is the only one whose projection comes
/// near the pointer. A top view projects on side of the camera, so a rapid that runs straight up from
/// the origin lands exactly on the point the move above it does, and a test that did not separate them
/// would be pinning which of two equally near moves the walk happens to reach first.
/// </remarks>
public class ToolpathPickerTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);
    private const double Radius = 10d;

    [Fact]
    public void Pick_FindsThePointOfThePathUnderThePointer()
    {
        // A rapid down to Z5, then a cut across it: the cut is the second segment, and the point in the
        // middle of it is at (10, 0, 5) — which is not an end of the segment, so the position has to
        // have been interpolated along it.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X0 Y0 Z5", "G1 X20 Y0 Z5 F300");
        ViewerCamera camera = TopView(geometry);

        Vector2 screen = Project(camera, new Vector3(10f, 0f, 5f));

        ToolpathHit? hit = ToolpathPicker.Pick(geometry, camera, Viewport, screen, Radius);

        hit.Should().NotBeNull("the pointer is on the cut");
        hit!.Value.SegmentIndex.Should().Be(1);
        hit.Value.MoveType.Should().Be(ToolpathMoveType.Cut);
        hit.Value.LineNumber.Should().Be(
            geometry.LineNumbers[1], "the hit names the line the segment came from");
        hit.Value.Position.X.Should().BeApproximately(10d, 0.05d);
        hit.Value.Position.Y.Should().BeApproximately(0d, 0.05d);
        hit.Value.Position.Z.Should().BeApproximately(5d, 0.05d);
        hit.Value.ScreenDistance.Should().BeLessThan(0.01d);
        hit.Value.Screen.X.Should().BeApproximately(screen.X, 0.01f,
            "the hit carries where it landed on screen, which is where the marker is drawn");
    }

    [Fact]
    public void Pick_ReportsTheMoveThePointBelongsTo()
    {
        // The approach rapid climbs to Y5 and the cut leaves from there, so halfway up the rapid is a
        // point of the rapid and of nothing else.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X0 Y5 Z5", "G1 X20 Y0 Z5 F300");
        ViewerCamera camera = TopView(geometry);

        ToolpathHit? hit = ToolpathPicker.Pick(geometry, camera, Viewport,
            Project(camera, new Vector3(0f, 2.5f, 2.5f)), Radius);

        hit.Should().NotBeNull();
        hit!.Value.SegmentIndex.Should().Be(0);
        hit.Value.MoveType.Should().Be(ToolpathMoveType.Rapid);
    }

    [Fact]
    public void Pick_PrefersTheNearestOfTwoPasses()
    {
        // Two cuts 20 mm apart, approached and left by rapids that run well away from both, so the one
        // the pointer is over has to win.
        ToolpathGeometry geometry = ViewerTestSupport.Build(
            "G0 X-5 Y-10 Z5", "G1 X25 Y-10 Z5 F300", "G0 X25 Y10 Z5", "G1 X-5 Y10 Z5 F300");
        ViewerCamera camera = TopView(geometry);

        ToolpathHit? lower = ToolpathPicker.Pick(geometry, camera, Viewport,
            Project(camera, new Vector3(10f, -10f, 5f)), Radius);
        ToolpathHit? upper = ToolpathPicker.Pick(geometry, camera, Viewport,
            Project(camera, new Vector3(10f, 10f, 5f)), Radius);

        lower!.Value.SegmentIndex.Should().Be(1, "the first pass is the first cut");
        lower.Value.Position.Y.Should().BeApproximately(-10d, 0.05d);

        upper!.Value.SegmentIndex.Should().Be(3, "the second pass is the one the pointer is over");
        upper.Value.Position.Y.Should().BeApproximately(10d, 0.05d);
    }

    [Fact]
    public void Pick_IsNothingWhenThePointerIsAwayFromThePath()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X-5 Y0 Z5", "G1 X25 Y0 Z5 F300");
        ViewerCamera camera = TopView(geometry);

        // The corner of the pane: the path runs across the middle of it and nowhere near this.
        ToolpathPicker.Pick(geometry, camera, Viewport, new Vector2(5f, 5f), Radius)
            .Should().BeNull("a reading has to be of the path, not of the pane");
    }

    [Theory]
    [InlineData(0d)]
    [InlineData(-5d)]
    public void Pick_WithoutARadius_IsNothing(double radius)
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X0 Y0 Z5", "G1 X20 Y0 Z5 F300");
        ViewerCamera camera = TopView(geometry);

        ToolpathPicker.Pick(geometry, camera, Viewport,
                Project(camera, new Vector3(10f, 0f, 5f)), radius)
            .Should().BeNull();
    }

    [Fact]
    public void Pick_DoesNothingForEmptyGeometry()
    {
        ToolpathPicker.Pick(ToolpathGeometry.Empty, new ViewerCamera(), Viewport,
                new Vector2(400f, 300f), Radius)
            .Should().BeNull();
    }

    [Fact]
    public void Pick_DoesNothingForAnEmptyViewport()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X0 Y0 Z5", "G1 X20 Y0 Z5 F300");

        ToolpathPicker.Pick(geometry, TopView(geometry), new ViewportSize(0d, 0d),
                new Vector2(0f, 0f), Radius)
            .Should().BeNull();
    }

    [Fact]
    public void Pick_SkipsTheSegmentsTheProjectionDrops()
    {
        // The move to Z200 has an endpoint behind the camera, which sits 100 units up: the viewport does
        // not draw it, so of its 20 mm only the part below the camera is drawn at all — and the readout
        // must not name a point of a segment the operator cannot see. The move that climbs straight up
        // from the origin stays in front, and projects to the middle of the pane.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X0 Y0 Z5", "G1 X20 Y0 Z200");
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);

        ToolpathPicker.Pick(geometry, camera, Viewport, new Vector2(400f, 300f), Radius)
            .Should().NotBeNull("the move that stays in front of the camera is drawn, and is picked");

        // Twenty pixels to the right: the only segment there is the one that climbs past the camera,
        // which would project right through this point had it not been dropped.
        ToolpathPicker.Pick(geometry, camera, Viewport, new Vector2(420f, 300f), Radius)
            .Should().BeNull("only a segment the viewport draws may be picked");
    }

    /// <summary>A top view framing the whole of <paramref name="geometry"/>.</summary>
    private static ViewerCamera TopView(ToolpathGeometry geometry)
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);
        camera.FitToBox(geometry.Bounds, Viewport);

        return camera;
    }

    /// <summary>The screen position of a machine-coordinate point in the test's view.</summary>
    private static Vector2 Project(ViewerCamera camera, Vector3 world)
    {
        camera.Project(world, Viewport, out Vector2 screen, out _).Should().BeTrue();
        return screen;
    }
}
