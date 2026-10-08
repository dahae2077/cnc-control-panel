using System.Numerics;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins the camera model: fitting a part into the viewport, the plane views, projection, and
/// the interaction math (orbit/pan/zoom). These are pure numbers, so they are checked as
/// numbers rather than through a rendered frame.
/// </summary>
public class ViewerCameraTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    private static GcodeBoundingBox Box(double minX, double minY, double minZ,
                                        double maxX, double maxY, double maxZ)
    {
        var box = new GcodeBoundingBox();
        box.AddPoint(new Point3D(minX, minY, minZ));
        box.AddPoint(new Point3D(maxX, maxY, maxZ));
        box.Conclude();
        return box;
    }

    private static GcodeBoundingBox SampleBox() => Box(-50d, -25d, -10d, 50d, 25d, 0d);

    private static Matrix4x4 ViewOf(ViewerCamera camera) => camera.GetViewMatrix();

    [Theory]
    [InlineData(ViewerCamera.Mode3D)]
    [InlineData(ViewerCamera.ModeXY)]
    [InlineData(ViewerCamera.ModeXZ)]
    [InlineData(ViewerCamera.ModeYZ)]
    public void FitToBox_KeepsEveryCornerInsideTheViewport(int mode)
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(mode);
        GcodeBoundingBox box = SampleBox();

        camera.FitToBox(box, Viewport);

        foreach (Vector3 corner in Corners(box))
        {
            camera.Project(corner, Viewport, out Vector2 screen, out _).Should().BeTrue();
            screen.X.Should().BeInRange(0f, (float)Viewport.Width);
            screen.Y.Should().BeInRange(0f, (float)Viewport.Height);
        }
    }

    [Fact]
    public void FitToBox_CentresTheCameraTargetOnTheBox()
    {
        var camera = new ViewerCamera();

        camera.FitToBox(SampleBox(), Viewport);

        ((double)camera.Target.X).Should().BeApproximately(0d, 1e-6);
        ((double)camera.Target.Y).Should().BeApproximately(0d, 1e-6);
        ((double)camera.Target.Z).Should().BeApproximately(-5d, 1e-6);
    }

    [Fact]
    public void FitToBox_RespectsTheMinimumDistance()
    {
        var camera = new ViewerCamera { MinDistance = 500d };

        camera.FitToBox(Box(0d, 0d, 0d, 0.01d, 0.01d, 0.01d), Viewport);

        camera.Distance.Should().Be(500d);
    }

    [Fact]
    public void FitToBox_IgnoresAnEmptyViewport()
    {
        var camera = new ViewerCamera();
        double distance = camera.Distance;

        camera.FitToBox(SampleBox(), new ViewportSize(0d, 600d));

        camera.Distance.Should().Be(distance);
    }

    [Fact]
    public void Project_MapsTheTargetToTheViewportCentre()
    {
        var camera = new ViewerCamera();
        camera.FitToBox(SampleBox(), Viewport);

        camera.Project(camera.Target, Viewport, out Vector2 screen, out _).Should().BeTrue();

        screen.X.Should().BeApproximately((float)(Viewport.Width / 2d), 1e-3f);
        screen.Y.Should().BeApproximately((float)(Viewport.Height / 2d), 1e-3f);
    }

    [Fact]
    public void Project_KeepsSquaresSquare()
    {
        // Equal world distances must come out as equal pixel distances on both axes; a wrong
        // aspect handling shows up here first.
        var camera = new ViewerCamera();
        camera.FitToBox(SampleBox(), Viewport);

        camera.Project(camera.Target, Viewport, out Vector2 origin, out _);
        camera.Project(camera.Target + new Vector3(1f, 0f, 0f), Viewport, out Vector2 alongX, out _);
        camera.Project(camera.Target + new Vector3(0f, 1f, 0f), Viewport, out Vector2 alongY, out _);

        float dx = Math.Abs(alongX.X - origin.X);
        float dy = Math.Abs(alongY.Y - origin.Y);

        dx.Should().BeApproximately(dy, 1e-3f);
    }

    [Fact]
    public void Project_RejectsPointsBehindTheCamera()
    {
        var camera = new ViewerCamera();   // default: above the origin, 100 units out

        camera.Project(new Vector3(0f, 0f, 150f), Viewport, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void Project_ReportsDepthFromTheCamera()
    {
        var camera = new ViewerCamera();

        camera.Project(new Vector3(0f, 0f, 40f), Viewport, out _, out double depth).Should().BeTrue();

        depth.Should().BeApproximately(60d, 1e-6);
    }

    [Fact]
    public void Project_RefusesAnEmptyViewport()
    {
        var camera = new ViewerCamera();

        camera.Project(Vector3.Zero, new ViewportSize(0d, 0d), out _, out _).Should().BeFalse();
    }

    [Fact]
    public void DefaultView_LooksDownAtThePartFromAbove()
    {
        var camera = new ViewerCamera();

        camera.ViewMode.Should().Be(ViewerCamera.Mode3D);
        camera.Position.Z.Should().BeGreaterThan(0f);
        camera.Forward.Z.Should().BeApproximately(-1f, 1e-6f);
        camera.UpDirection.Y.Should().BeApproximately(1f, 1e-6f);
        camera.Right.X.Should().BeApproximately(1f, 1e-6f);
    }

    [Fact]
    public void SetViewMode_XZ_LooksAlongPositiveYWithZUp()
    {
        var camera = new ViewerCamera();

        camera.SetViewMode(ViewerCamera.ModeXZ);

        camera.Forward.Y.Should().BeApproximately(1f, 1e-6f);
        camera.UpDirection.Z.Should().BeApproximately(1f, 1e-6f);
        camera.Position.Y.Should().BeLessThan(0f);
        camera.IsPlaneLocked.Should().BeTrue();
    }

    [Fact]
    public void SetViewMode_YZ_LooksAlongNegativeX()
    {
        var camera = new ViewerCamera();

        camera.SetViewMode(ViewerCamera.ModeYZ);

        camera.Forward.X.Should().BeApproximately(-1f, 1e-6f);
        camera.UpDirection.Z.Should().BeApproximately(1f, 1e-6f);
        camera.Position.X.Should().BeGreaterThan(0f);
    }

    [Fact]
    public void SetViewMode_UnknownValue_FallsBackToTheFreeView()
    {
        var camera = new ViewerCamera();

        camera.SetViewMode(99);

        camera.ViewMode.Should().Be(ViewerCamera.Mode3D);
        camera.IsPlaneLocked.Should().BeFalse();
    }

    [Fact]
    public void Orbit_KeepsTheTargetAndDistanceAndStaysOrthonormal()
    {
        var camera = new ViewerCamera();
        camera.FitToBox(SampleBox(), Viewport);
        Vector3 target = camera.Target;
        double distance = camera.Distance;

        camera.Orbit(120d, -60d);

        camera.Target.Should().Be(target);
        camera.Distance.Should().Be(distance);
        camera.Forward.Length().Should().BeApproximately(1f, 1e-6f);
        Vector3.Dot(camera.Forward, camera.UpDirection).Should().BeApproximately(0f, 1e-6f);
        camera.ViewMode.Should().Be(ViewerCamera.Mode3D);
    }

    [Fact]
    public void Orbit_ClampsAtThePoles()
    {
        var camera = new ViewerCamera();

        camera.Orbit(0d, 100000d);
        camera.Pitch.Should().BeApproximately(Math.PI / 2d, 1e-9);

        camera.Orbit(0d, -200000d);
        camera.Pitch.Should().BeApproximately(-Math.PI / 2d, 1e-9);
    }

    [Fact]
    public void Orbit_LeavesAPlaneViewBehind()
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);

        camera.Orbit(30d, 0d);

        camera.ViewMode.Should().Be(ViewerCamera.Mode3D,
            "a standard view is a place to start from, not a lock the drag has to respect");
        camera.IsPlaneLocked.Should().BeFalse();
    }

    /// <summary>
    /// The rotation rate is the "feel" of the gesture: a sweep of the pane has to be worth about a
    /// turn, so the part can be placed. The first cut was half a degree per pixel, which turned the
    /// part more than twice over in the same sweep and read as jumpy rather than as turning.
    /// </summary>
    [Fact]
    public void Orbit_TurnsThePartAboutOnceAcrossThePane()
    {
        var camera = new ViewerCamera();

        camera.Orbit(1000d, 0d);

        double degrees = Math.Abs(camera.Yaw) * 180d / Math.PI;

        degrees.Should().BeInRange(120d, 360d);
    }

    [Fact]
    public void Pan_SlidesTheTargetPerpendicularToTheViewDirection()
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);
        Vector3 forward = camera.Forward;
        Vector3 target = camera.Target;

        camera.Pan(100d, 0d, Viewport);

        camera.Forward.Should().Be(forward);
        camera.Target.Z.Should().Be(target.Z);
        camera.Target.X.Should().BeLessThan(target.X, "dragging right must move the part right on screen");
        Vector3.Dot(camera.Target - target, forward).Should().BeApproximately(0f, 1e-6f);
    }

    [Fact]
    public void Pan_MovesTheWorldByTheDragDistanceAtTheTargetPlane()
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);

        // 100 pixels of drag in a 600 pixel high viewport covers a sixth of the visible height.
        double visibleHeight = 2d * camera.Distance * Math.Tan(camera.FieldOfView * Math.PI / 360d);
        double expected = 100d / Viewport.Height * visibleHeight;

        camera.Pan(100d, 0d, Viewport);

        Math.Abs((double)camera.Target.X).Should().BeApproximately(expected, 1e-6);
    }

    [Fact]
    public void Pan_IgnoresAnEmptyViewport()
    {
        var camera = new ViewerCamera();

        camera.Pan(100d, 100d, new ViewportSize(0d, 0d));

        camera.Target.Should().Be(Vector3.Zero);
    }

    [Fact]
    public void Zoom_MovesCloserAndAway()
    {
        var camera = new ViewerCamera();
        double start = camera.Distance;

        camera.Zoom(1d);
        camera.Distance.Should().BeLessThan(start);

        camera.Zoom(-1d);
        camera.Distance.Should().BeApproximately(start, 1e-9);
    }

    [Fact]
    public void Zoom_ClampsAtTheMinimumDistance()
    {
        var camera = new ViewerCamera { MinDistance = 10d };

        camera.Zoom(1000d);

        camera.Distance.Should().Be(10d);
    }

    [Theory]
    [InlineData(2d)]
    [InlineData(-2d)]
    public void ZoomAt_KeepsThePointUnderThePointerWhereItIs(double notches)
    {
        var camera = new ViewerCamera();
        camera.FitToBox(SampleBox(), Viewport);

        // A point on the target plane, off centre: the plane the pivot is taken on, where both
        // projections agree on scale.
        Vector3 point = camera.Target + camera.Right * 12f + camera.UpDirection * 7f;

        camera.Project(point, Viewport, out Vector2 pointer, out _).Should().BeTrue();
        double before = camera.Distance;

        camera.ZoomAt(notches, pointer, Viewport);

        (camera.Distance < before).Should().Be(notches > 0d);

        camera.Project(point, Viewport, out Vector2 after, out _).Should().BeTrue();
        after.X.Should().BeApproximately(pointer.X, 1e-3f);
        after.Y.Should().BeApproximately(pointer.Y, 1e-3f);
    }

    [Fact]
    public void ZoomAt_WithNoViewport_ZoomsAboutTheTarget()
    {
        var camera = new ViewerCamera();
        double before = camera.Distance;

        camera.ZoomAt(1d, new Vector2(700f, 100f), new ViewportSize(0d, 0d));

        camera.Distance.Should().BeLessThan(before);
        camera.Target.Should().Be(Vector3.Zero, "there is no pointer to pivot on without a viewport");
    }

    [Fact]
    public void SetView_RestoresTheSameOrientation()
    {
        var source = new ViewerCamera();
        source.FitToBox(SampleBox(), Viewport);

        var restored = new ViewerCamera();
        restored.SetView(source.Position, source.LookDirection, source.UpDirection);

        restored.Position.X.Should().BeApproximately(source.Position.X, 1e-4f);
        restored.Position.Y.Should().BeApproximately(source.Position.Y, 1e-4f);
        restored.Position.Z.Should().BeApproximately(source.Position.Z, 1e-4f);
        restored.LookDirection.X.Should().BeApproximately(source.LookDirection.X, 1e-4f);
        restored.Forward.Y.Should().BeApproximately(source.Forward.Y, 1e-6f);
        restored.UpDirection.Y.Should().BeApproximately(source.UpDirection.Y, 1e-6f);
        restored.Distance.Should().BeApproximately(source.Distance, 1e-6);
    }

    [Fact]
    public void SetView_AcceptsTheLegacyTiltedTopViewHint()
    {
        // The WPF viewer saved (0, 1, 1) as the top-view up vector; it is not perpendicular to
        // the view direction and must still restore the same screen orientation.
        var camera = new ViewerCamera();

        camera.SetView(new Vector3(0f, 0f, 100f), new Vector3(0f, 0f, -100f), new Vector3(0f, 1f, 1f));

        camera.Forward.Z.Should().BeApproximately(-1f, 1e-6f);
        camera.UpDirection.Y.Should().BeApproximately(1f, 1e-6f);
        camera.Right.X.Should().BeApproximately(1f, 1e-6f);
    }

    [Fact]
    public void SetView_IgnoresADegenerateLookDirection()
    {
        var camera = new ViewerCamera();
        Vector3 before = camera.Position;

        camera.SetView(Vector3.Zero, Vector3.Zero, Vector3.UnitY);

        camera.Position.Should().Be(before);
    }

    [Fact]
    public void FieldOfView_IsClampedToAUsableRange()
    {
        var camera = new ViewerCamera { FieldOfView = 1000d };
        camera.FieldOfView.Should().Be(179d);

        camera.FieldOfView = 0d;
        camera.FieldOfView.Should().Be(1d);
    }

    [Fact]
    public void GetViewMatrix_PutsTheTargetInFrontOfTheCamera()
    {
        var camera = new ViewerCamera();

        Vector3 inViewSpace = Vector3.Transform(camera.Target, ViewOf(camera));

        inViewSpace.X.Should().BeApproximately(0f, 1e-4f);
        inViewSpace.Y.Should().BeApproximately(0f, 1e-4f);
        inViewSpace.Z.Should().BeApproximately((float)-camera.Distance, 1e-3f);
    }

    [Fact]
    public void PerspectiveAndOrthographic_ShareTheSameApparentSize()
    {
        var camera = new ViewerCamera();
        camera.FitToBox(SampleBox(), Viewport);
        Vector3 point = camera.Target + new Vector3(10f, 0f, 0f);

        camera.Orthographic = true;
        camera.Project(point, Viewport, out Vector2 orthographic, out _);

        camera.Orthographic = false;
        camera.Project(point, Viewport, out Vector2 perspective, out _);

        perspective.X.Should().BeApproximately(orthographic.X, 1e-3f);
        perspective.Y.Should().BeApproximately(orthographic.Y, 1e-3f);
    }

    private static IEnumerable<Vector3> Corners(GcodeBoundingBox box)
    {
        for (int i = 0; i < 8; i++)
        {
            yield return new Vector3(
                (i & 1) == 0 ? (float)box.Min[0] : (float)box.Max[0],
                (i & 2) == 0 ? (float)box.Min[1] : (float)box.Max[1],
                (i & 4) == 0 ? (float)box.Min[2] : (float)box.Max[2]);
        }
    }
}
