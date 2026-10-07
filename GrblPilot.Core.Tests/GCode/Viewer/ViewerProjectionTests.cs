using System.Numerics;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins the batched projection: one <see cref="ViewerProjection"/> must place every point exactly
/// where the camera's own math does, for every view mode, zoom and projection kind.
/// <para>
/// The toolpath projector runs this in its inner loop once per segment, so the check is against an
/// independent expression of the camera model written out here — comparing the batched call with
/// <c>ViewerCamera.Project</c> would only compare a function with itself, because that call is built
/// on the same type.
/// </para>
/// </summary>
public class ViewerProjectionTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    /// <summary>View modes and zooms to check: (mode, zoom factor, orthographic).</summary>
    public static TheoryData<int, double, bool> Views() => new()
    {
        { ViewerCamera.Mode3D, 1d, true },
        { ViewerCamera.Mode3D, 40d, false },
        { ViewerCamera.ModeXY, 1d, true },
        { ViewerCamera.ModeXY, 250d, false },
        { ViewerCamera.ModeXZ, 6d, true },
        { ViewerCamera.ModeYZ, 6d, false }
    };

    [Theory]
    [MemberData(nameof(Views))]
    public void Project_AgreesWithTheCameraModelPointByPoint(int mode, double zoom, bool orthographic)
    {
        ViewerCamera camera = Camera(mode, zoom, orthographic);
        ViewerProjection projection = camera.CreateProjection(Viewport);

        foreach (Vector3 point in Points())
        {
            bool visible = Oracle(camera, point, out Vector2 expected, out double depth);
            bool batched = projection.Project(point, out Vector2 screen, out double batchedDepth);

            batched.Should().Be(visible, "the same point is in front of the camera either way");

            if (!visible)
                continue;

            screen.X.Should().BeApproximately(expected.X, Tolerance(expected.X));
            screen.Y.Should().BeApproximately(expected.Y, Tolerance(expected.Y));
            batchedDepth.Should().BeApproximately(depth, 1e-3d + 1e-6d * depth);
        }
    }

    [Fact]
    public void Project_PutsTheTargetInTheViewportCentre()
    {
        var camera = new ViewerCamera();

        camera.FitToBox(Box(-50d, -25d, -10d, 50d, 25d, 0d), Viewport);

        camera.CreateProjection(Viewport).Project(camera.Target, out Vector2 screen, out _)
            .Should().BeTrue();

        screen.X.Should().BeApproximately((float)(Viewport.Width / 2d), 1e-3f);
        screen.Y.Should().BeApproximately((float)(Viewport.Height / 2d), 1e-3f);
    }

    [Fact]
    public void Project_DropsAPointAtOrBehindTheNearPlane()
    {
        var camera = new ViewerCamera();

        // The default camera sits 100 units above the origin, looking down: a point at Z=200 is
        // behind it, one at Z=40 is in front.
        ViewerProjection projection = camera.CreateProjection(Viewport);

        projection.Project(new Vector3(0f, 0f, 200f), out _, out _)
            .Should().BeFalse("the point is behind the camera");

        projection.Project(new Vector3(0f, 0f, 40f), out _, out _)
            .Should().BeTrue();
    }

    [Fact]
    public void Project_DropsEveryPointWithoutAViewport()
    {
        var camera = new ViewerCamera();

        ViewerProjection projection = camera.CreateProjection(new ViewportSize(0d, 0d));

        foreach (Vector3 point in Points())
            projection.Project(point, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void Project_KeepsTheViewItWasCreatedWith()
    {
        // This is what makes the batched projection worth having: the view matrix is taken once, so a
        // projector may walk a whole program with it. Moving the camera afterwards must not change
        // what the points already in hand project to.
        var camera = new ViewerCamera();

        camera.FitToBox(Box(-50d, -25d, -10d, 50d, 25d, 0d), Viewport);

        ViewerProjection projection = camera.CreateProjection(Viewport);

        projection.Project(camera.Target, out Vector2 before, out _);

        camera.Orbit(120d, 40d);
        camera.Zoom(3d);

        projection.Project(camera.Target, out Vector2 after, out _);

        after.X.Should().Be(before.X);
        after.Y.Should().Be(before.Y);
    }

    /// <summary>A camera in the given mode, zoomed by a factor and projecting the given way.</summary>
    private static ViewerCamera Camera(int mode, double zoom, bool orthographic)
    {
        var camera = new ViewerCamera { FieldOfView = 30d, Orthographic = orthographic };

        camera.SetViewMode(mode);
        camera.FitToBox(Box(-50d, -25d, -10d, 50d, 25d, 0d), Viewport);

        if (!orthographic)
            camera.SetViewMode(ViewerCamera.Mode3D);

        camera.Zoom(Math.Log(zoom) / Math.Log(1.1d));
        camera.Orbit(30d, 12d);

        return camera;
    }

    /// <summary>Points spread around the origin, well inside and well outside the fitted view.</summary>
    private static IEnumerable<Vector3> Points()
    {
        foreach (float x in new[] { -60f, -25f, 0f, 25f, 60f })
        {
            foreach (float y in new[] { -30f, 0f, 30f })
            {
                foreach (float z in new[] { -12f, -5f, 0f, 5f })
                    yield return new Vector3(x, y, z);
            }
        }

        yield return new Vector3(0f, 0f, 150f);
        yield return new Vector3(500f, 500f, 0f);
    }

    /// <summary>The camera model written out independently, as the frame the projection must agree with.</summary>
    private static bool Oracle(ViewerCamera camera, Vector3 world, out Vector2 screen, out double depth)
    {
        screen = default;
        depth = 0d;

        if (Viewport.IsEmpty)
            return false;

        Vector3 viewSpace = Vector3.Transform(world,
            Matrix4x4.CreateLookAt(camera.Position, camera.Target, camera.UpDirection));

        depth = -viewSpace.Z;

        if (depth <= 1e-4d)
            return false;

        double halfHeight = (camera.Orthographic ? camera.Distance : depth) *
                            Math.Tan(camera.FieldOfView * Math.PI / 360d);

        double ndcX = viewSpace.X / (halfHeight * Viewport.Aspect);
        double ndcY = viewSpace.Y / halfHeight;

        screen = new Vector2(
            (float)((ndcX * 0.5d + 0.5d) * Viewport.Width),
            (float)((0.5d - ndcY * 0.5d) * Viewport.Height));

        return true;
    }

    /// <summary>Pixels of slack: the projection works in single precision, the oracle in double.</summary>
    private static float Tolerance(float expected) => 0.05f + 1e-4f * MathF.Abs(expected);

    private static GcodeBoundingBox Box(double minX, double minY, double minZ,
                                       double maxX, double maxY, double maxZ)
    {
        var box = new GcodeBoundingBox();
        box.AddPoint(new Point3D(minX, minY, minZ));
        box.AddPoint(new Point3D(maxX, maxY, maxZ));
        box.Conclude();
        return box;
    }
}
