using System.Numerics;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins the plane the viewer cuts the path with: which moves are kept, which are dropped, and that a move
/// crossing the plane is cut at it rather than dropped whole — the short path is what would read as a move
/// the program does not make.
/// </summary>
public class ToolpathSliceTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    [Fact]
    public void NoSlice_KeepsEveryMove()
    {
        ToolpathSlice slice = ToolpathSlice.None;

        slice.IsNone.Should().BeTrue();
        slice.Clip(new Vector3(0f, 0f, -50f), new Vector3(0f, 0f, 50f), out Vector3 from, out Vector3 to)
            .Should().BeTrue();

        from.Should().Be(new Vector3(0f, 0f, -50f));
        to.Should().Be(new Vector3(0f, 0f, 50f));
    }

    [Fact]
    public void AMoveAboveThePlane_IsKeptWhileWhatIsAboveIsKept()
    {
        var slice = new ToolpathSlice(true, 2, 0d, KeepAbove: true);

        slice.Clip(new Vector3(0f, 0f, 5f), new Vector3(10f, 0f, 20f), out _, out _).Should().BeTrue();
        slice.Clip(new Vector3(0f, 0f, -5f), new Vector3(10f, 0f, -20f), out _, out _).Should().BeFalse(
            "the whole move is on the hidden side of the plane");
    }

    [Fact]
    public void TheKeptSide_CanBeTheOneBelowThePlane()
    {
        var slice = new ToolpathSlice(true, 2, 0d, KeepAbove: false);

        slice.Clip(new Vector3(0f, 0f, 5f), new Vector3(10f, 0f, 20f), out _, out _).Should().BeFalse();
        slice.Clip(new Vector3(0f, 0f, -5f), new Vector3(10f, 0f, -20f), out _, out _).Should().BeTrue();
    }

    [Fact]
    public void AMoveOnThePlane_CountsAsBeingOnTheKeptSide()
    {
        var slice = new ToolpathSlice(true, 2, 0d, KeepAbove: true);

        slice.Clip(new Vector3(0f, 0f, 0f), new Vector3(10f, 0f, 0f), out _, out _).Should().BeTrue();
    }

    [Fact]
    public void AMoveCrossingThePlane_IsCutAtIt()
    {
        var slice = new ToolpathSlice(true, 2, 0d, KeepAbove: true);

        slice.Clip(new Vector3(0f, 0f, -10f), new Vector3(0f, 0f, 10f), out Vector3 from, out Vector3 to)
            .Should().BeTrue();

        from.Z.Should().BeApproximately(0f, 1e-4f, "the kept part starts where the move meets the plane");
        to.Z.Should().Be(10f);
    }

    [Fact]
    public void AMoveCrossingTheOtherWay_IsCutAtTheFarEnd()
    {
        var slice = new ToolpathSlice(true, 2, 0d, KeepAbove: true);

        slice.Clip(new Vector3(4f, 5f, 10f), new Vector3(4f, 5f, -10f), out Vector3 from, out Vector3 to)
            .Should().BeTrue();

        from.Z.Should().Be(10f);
        to.Z.Should().BeApproximately(0f, 1e-4f);
        from.X.Should().Be(4f, "the part kept is the move's own, not a point invented from the plane");
        to.Y.Should().Be(5f);
    }

    [Fact]
    public void TheAxisPicked_DecidesWhichCoordinateThePlaneStandsOn()
    {
        var slice = new ToolpathSlice(true, 0, 5d, KeepAbove: true);

        // The move runs along X, so it crosses an X plane whatever its Y and Z are.
        slice.Clip(new Vector3(0f, 100f, 100f), new Vector3(10f, 100f, 100f), out Vector3 from, out Vector3 to)
            .Should().BeTrue();

        from.X.Should().BeApproximately(5f, 1e-4f);
        to.X.Should().Be(10f);
    }

    [Fact]
    public void AProjectedSlice_DrawsOnlyTheMovesItKeeps()
    {
        ToolpathGeometry geometry = TwoPasses();
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);
        camera.FitToBox(geometry.Bounds, Viewport);

        var whole = new ToolpathProjection();
        ToolpathProjector.Project(geometry, camera, Viewport, 0, whole);

        var sliced = new ToolpathProjection();
        ToolpathProjector.Project(geometry, camera, Viewport, 0, sliced,
            slice: new ToolpathSlice(true, 1, 10d, KeepAbove: true));

        whole.CutLength.Should().Be(8, "two cutting moves, four pixel coordinates each");
        sliced.CutLength.Should().Be(4, "the pass below the plane is on the hidden side of it");
    }

    /// <summary>Two cutting moves along X, one at Y = 0 and one at Y = 20.</summary>
    private static ToolpathGeometry TwoPasses()
    {
        var segments = new float[2 * ToolpathGeometry.FloatsPerSegment];
        var kinds = new byte[2];
        var lines = new uint[2];
        var bounds = new GcodeBoundingBox();

        Add(0, 0f, 0f, 20f, 0f);
        Add(1, 0f, 20f, 20f, 20f);

        bounds.AddPoint(new Point3D(0d, 0d, 0d));
        bounds.AddPoint(new Point3D(20d, 20d, 0d));
        bounds.Conclude();

        return new ToolpathGeometry(segments, kinds, lines, bounds);

        void Add(int index, float x1, float y1, float x2, float y2)
        {
            int offset = index * ToolpathGeometry.FloatsPerSegment;

            segments[offset] = x1;
            segments[offset + 1] = y1;
            segments[offset + 3] = x2;
            segments[offset + 4] = y2;
            kinds[index] = (byte)ToolpathMoveType.Cut;
            lines[index] = (uint)(index + 1);
        }
    }
}
