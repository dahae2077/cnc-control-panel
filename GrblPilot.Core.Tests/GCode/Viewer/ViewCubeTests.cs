using System.Numerics;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins the corner widgets' geometry: which way a world axis points on screen, how big the cube
/// is drawn, and which view a click on it asks for. That last one is what makes
/// <c>ShowViewCube</c> a control instead of a setting nothing reads.
/// </summary>
public class ViewCubeTests
{
    private static ViewerCamera Camera(int viewMode)
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(viewMode);
        return camera;
    }

    [Fact]
    public void Direction_SeenFromAbove_IsScreenRightAndScreenUp()
    {
        ViewerCamera camera = Camera(ViewerCamera.ModeXY);   // looking down -Z

        Vector2 x = ViewCube.Direction(camera, Vector3.UnitX);
        x.X.Should().BeApproximately(1f, 1e-5f);
        x.Y.Should().BeApproximately(0f, 1e-5f);

        Vector2 y = ViewCube.Direction(camera, Vector3.UnitY);
        y.X.Should().BeApproximately(0f, 1e-5f);
        y.Y.Should().BeApproximately(-1f, 1e-5f, "screen Y grows downwards");

        ViewCube.Direction(camera, Vector3.UnitZ).Should().Be(Vector2.Zero,
            "an axis aimed at the viewer has no on-screen direction");
    }

    [Fact]
    public void Direction_SeenFromTheFront_PutsZUpOnScreen()
    {
        ViewerCamera camera = Camera(ViewerCamera.ModeXZ);   // looking along +Y

        Vector2 z = ViewCube.Direction(camera, Vector3.UnitZ);
        z.X.Should().BeApproximately(0f, 1e-5f);
        z.Y.Should().BeApproximately(-1f, 1e-5f);
    }

    [Fact]
    public void Corners_LandOnTheWidgetRadius()
    {
        Vector2[] corners = ViewCube.Corners(Camera(ViewerCamera.Mode3D), 20f);

        corners.Should().HaveCount(8);
        corners.Max(c => c.Length()).Should().BeApproximately(20f, 1e-4f);
    }

    [Fact]
    public void Edges_JoinEveryPairThatDiffersInOneAxis()
    {
        var edges = ViewCube.Edges().ToList();

        edges.Should().HaveCount(12);
        edges.Should().OnlyContain(e => e.From < e.To);
    }

    [Fact]
    public void Corner_IsTheIndexBitsAsSigns()
    {
        ViewCube.Corner(0).Should().Be(new Vector3(-1f, -1f, -1f));
        ViewCube.Corner(7).Should().Be(new Vector3(1f, 1f, 1f));
        ViewCube.Corner(5).Should().Be(new Vector3(1f, -1f, 1f));
    }

    [Theory]
    [InlineData(1f, 0f, 0f)]
    [InlineData(-1f, 0f, 0f)]
    [InlineData(0f, 1f, 0f)]
    [InlineData(0f, -1f, 0f)]
    [InlineData(0f, 0f, 1f)]
    [InlineData(0f, 0f, -1f)]
    public void FaceCorners_AreTheFourOnThatSide_InARing(float x, float y, float z)
    {
        // The face is shaded as one quad, so its four corners have to be the four that are on that
        // side *and* go round it — any other order crosses the quad over itself. Picking them from
        // an index pattern instead of from the side made a +X face come out as the -Z one.
        var axis = new Vector3(x, y, z);

        int[] face = ViewCube.FaceCorners(axis);

        face.Should().HaveCount(4);
        face.Should().OnlyHaveUniqueItems();

        foreach (int index in face)
            Vector3.Dot(ViewCube.Corner(index), axis).Should().Be(1f, "that corner is on this side");

        for (int i = 0; i < face.Length; i++)
        {
            // Neighbours on a face differ in exactly one axis, which is what makes it a ring.
            int bits = System.Numerics.BitOperations.PopCount((uint)(face[i] ^ face[(i + 1) % 4]));

            bits.Should().Be(1);
        }
    }

    [Fact]
    public void ClickingTheMiddleOfTheCube_AsksForTheFreeView() =>
        ViewCube.HitTest(Camera(ViewerCamera.ModeXY), new Vector2(2f, 2f), 20d)
            .Should().Be(ViewerCamera.Mode3D);

    [Fact]
    public void ClickingTheRightOfTheCube_AsksForTheRightView()
    {
        // Seen from above, +X is screen right, so the right of the cube is the right view.
        ViewCube.HitTest(Camera(ViewerCamera.ModeXY), new Vector2(18f, 0f), 20d)
            .Should().Be(ViewerCamera.ModeYZ);
    }

    [Fact]
    public void ClickingTheTopOfTheCube_InTheFrontView_AsksForTheTopView()
    {
        // Seen from the front, +Z is screen up, so the top of the cube is the top view.
        ViewCube.HitTest(Camera(ViewerCamera.ModeXZ), new Vector2(0f, -18f), 20d)
            .Should().Be(ViewerCamera.ModeXY);
    }

    [Fact]
    public void ClickingOutsideTheCube_IsNotAClick() =>
        ViewCube.HitTest(Camera(ViewerCamera.ModeXY), new Vector2(40f, 0f), 20d).Should().BeNull();

    [Fact]
    public void ACubeWithNoSize_IsNeverAClick() =>
        ViewCube.HitTest(Camera(ViewerCamera.ModeXY), Vector2.Zero, 0d).Should().BeNull();
}
