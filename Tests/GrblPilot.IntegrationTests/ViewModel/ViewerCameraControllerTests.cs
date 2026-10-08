using System.Numerics;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins what the viewer's camera does on its own: framing the part, the standard views, the view kept in
/// the settings, and the pointer-anchored zoom.
/// </summary>
/// <remarks>
/// The same contract the view model is held to (<c>GCodeViewerViewModelTests</c>), stated at the
/// collaborator — including the pane it is measured against, which is why the viewport is set here rather
/// than assumed.
/// </remarks>
public class ViewerCameraControllerTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    private static ViewerCameraController Create(out GCodeViewerConfig config)
    {
        config = new GCodeViewerConfig();
        return new ViewerCameraController(config);
    }

    /// <summary>A 20 mm part along X, so a fit has something to frame.</summary>
    private static GcodeBoundingBox Part() => ViewerGeometryFixture.AlongX(0d, 20d).Bounds;

    [Fact]
    public void FramingWithoutAViewport_LeavesTheCameraAlone()
    {
        ViewerCameraController controller = Create(out _);
        double distance = controller.Camera.Distance;

        controller.FitToBox(Part());

        controller.Camera.Distance.Should().Be(distance,
            "nothing has said how big the pane is, and a fit that guessed would frame the part wrongly");
    }

    [Fact]
    public void FramingThePart_PutsTheCameraOnIt()
    {
        ViewerCameraController controller = Create(out _);
        controller.SetViewport(Viewport);

        controller.FitToBox(Part());

        ((double)controller.Camera.Target.X).Should().BeApproximately(10d, 1e-3d);
        ((double)controller.Camera.Target.Y).Should().BeApproximately(0d, 1e-3d);
    }

    [Fact]
    public void SetViewMode_RecordsTheModeInTheSettings()
    {
        ViewerCameraController controller = Create(out GCodeViewerConfig config);

        controller.SetViewMode(ViewerCamera.ModeXZ);

        controller.Camera.ViewMode.Should().Be(ViewerCamera.ModeXZ);
        config.ViewMode.Should().Be(ViewerCamera.ModeXZ);
    }

    [Fact]
    public void Navigating_OrbitingAPlaneView_LeavesItAndRecordsTheFreeView()
    {
        ViewerCameraController controller = Create(out GCodeViewerConfig config);
        controller.SetViewport(Viewport);
        controller.SetViewMode(ViewerCamera.ModeXY);

        controller.Navigate(ViewerDrag.Rotate, 40d, 0d);

        controller.Camera.ViewMode.Should().Be(ViewerCamera.Mode3D);
        controller.Camera.IsPlaneLocked.Should().BeFalse();
        config.ViewMode.Should().Be(ViewerCamera.Mode3D,
            "the saved mode must follow the camera out of the plane view it was dragged off");
    }

    [Fact]
    public void Navigating_PanningSlidesTheCameraByThePaneItIsMeasuredAgainst()
    {
        ViewerCameraController controller = Create(out _);
        Vector3 before = controller.Camera.Target;

        // A pan is a distance in pixels, so without a pane to measure it against there is nothing to
        // turn it into machine units and the camera must not move.
        controller.Navigate(ViewerDrag.Pan, 60d, 0d);
        controller.Camera.Target.Should().Be(before);

        controller.SetViewport(Viewport);
        controller.Navigate(ViewerDrag.Pan, 60d, 0d);

        controller.Camera.Target.Should().NotBe(before, "a pan of sixty pixels must slide the camera");
    }

    [Fact]
    public void ZoomingAboutThePointer_ZoomsAboutThePointer()
    {
        ViewerCameraController controller = Create(out _);
        controller.SetViewport(Viewport);

        double distance = controller.Camera.Distance;
        Vector3 target = controller.Camera.Target;

        controller.ZoomAtPointer(1d, new Vector2(795f, 5f));

        controller.Camera.Distance.Should().BeLessThan(distance);
        controller.Camera.Target.Should().NotBe(target,
            "zooming about a corner pulls the target out to it, not about the middle of the pane");
    }

    [Fact]
    public void SavingAView_PutsTheCameraInTheSettings_AndRestoresIt()
    {
        ViewerCameraController controller = Create(out GCodeViewerConfig config);
        controller.SetViewport(Viewport);
        controller.SetViewMode(ViewerCamera.ModeYZ);
        controller.Camera.Zoom(3d);

        controller.CanRestoreView.Should().BeFalse("nothing has been saved yet");

        controller.Save();

        controller.CanRestoreView.Should().BeTrue();
        config.ViewMode.Should().Be(ViewerCamera.ModeYZ);

        Vector3 saved = controller.Camera.Position;

        controller.Camera.Orbit(120d, -60d);
        controller.Camera.Zoom(-5d);
        controller.Camera.Position.Should().NotBe(saved);

        controller.Restore();

        controller.Camera.Position.X.Should().BeApproximately(saved.X, 1e-3f);
        controller.Camera.Position.Y.Should().BeApproximately(saved.Y, 1e-3f);
        controller.Camera.Position.Z.Should().BeApproximately(saved.Z, 1e-3f);
        controller.Camera.IsPlaneLocked.Should().BeTrue("the mode it was saved in comes back with it");
    }

    [Fact]
    public void RestoringWithoutASave_LeavesTheCameraWhereItIs()
    {
        ViewerCameraController controller = Create(out _);
        controller.SetViewport(Viewport);

        // Tilt off the pole first: at a straight top view the camera position does not depend on the yaw,
        // so an orbit in yaw alone would leave it where it was.
        controller.Camera.Orbit(0d, -60d);
        controller.Camera.Zoom(2d);
        Vector3 position = controller.Camera.Position;

        controller.Restore();

        controller.CanRestoreView.Should().BeFalse();
        controller.Camera.Position.Should().Be(position);
    }
}
