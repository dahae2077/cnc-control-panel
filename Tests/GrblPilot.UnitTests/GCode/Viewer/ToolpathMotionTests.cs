using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Geometry maths the viewer follows the tool with: interpolation between two reported positions,
/// and how far a reported position is from a segment of the path.
/// </summary>
public class ToolpathMotionTests
{
    [Fact]
    public void PositionOnSegment_InterpolatesAllThreeAxes()
    {
        var start = new Point3D(0d, 10d, -5d);
        var end = new Point3D(20d, 0d, 5d);

        ToolpathMotion.PositionOnSegment(start, end, 0.5d)
            .Should().Be(new Point3D(10d, 5d, 0d));

        ToolpathMotion.PositionOnSegment(start, end, 2d)
            .Should().Be(end, "the marker never runs past what the controller reported");
    }

    [Fact]
    public void DistanceToSegment_IsZeroOnTheSegment()
    {
        var start = new Point3D(0d, 0d, 0d);
        var end = new Point3D(10d, 0d, 0d);

        ToolpathMotion.DistanceToSegment(start, end, new Point3D(5d, 0d, 0d))
            .Should().BeApproximately(0d, 1e-9, "a machine part way along a cut is on the path");
    }

    [Fact]
    public void DistanceToSegment_MeasuresSideways()
    {
        var start = new Point3D(0d, 0d, 0d);
        var end = new Point3D(10d, 0d, 0d);

        ToolpathMotion.DistanceToSegment(start, end, new Point3D(3d, 4d, 0d))
            .Should().BeApproximately(4d, 1e-9);
    }

    [Fact]
    public void DistanceToSegment_ClampsToTheEndpoints()
    {
        var start = new Point3D(0d, 0d, 0d);
        var end = new Point3D(10d, 0d, 0d);

        // Past the end: measured from the end, not from the (infinite) line through the segment.
        ToolpathMotion.DistanceToSegment(start, end, new Point3D(14d, 0d, 0d))
            .Should().BeApproximately(4d, 1e-9);

        ToolpathMotion.DistanceToSegment(start, end, new Point3D(-3d, 0d, 0d))
            .Should().BeApproximately(3d, 1e-9);
    }

    [Fact]
    public void DistanceToSegment_OfAZeroLengthMove_IsTheDistanceToThePoint()
    {
        var point = new Point3D(5d, 5d, 0d);

        ToolpathMotion.DistanceToSegment(point, point, new Point3D(5d, 8d, 0d))
            .Should().BeApproximately(3d, 1e-9);
    }

    [Fact]
    public void Distance_IsTheStraightLineBetweenThePoints()
    {
        ToolpathMotion.Distance(new Point3D(1d, 2d, 3d), new Point3D(1d, 2d, 8d))
            .Should().BeApproximately(5d, 1e-9);
    }

    [Fact]
    public void LengthOf_AddsUpOnlyTheMovesOfThatKind()
    {
        // A rapid out and a cut back, both 10 mm along X: the two kinds are added up apart.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10", "G1 X0");

        ToolpathMotion.LengthOf(geometry, ToolpathMoveType.Rapid).Should().BeApproximately(10d, 1e-6);
        ToolpathMotion.LengthOf(geometry, ToolpathMoveType.Cut).Should().BeApproximately(10d, 1e-6);
        ToolpathMotion.LengthOf(geometry, ToolpathMoveType.Retract).Should().Be(0d);
    }

    [Fact]
    public void LengthOf_MeasuresTheWholeMoveAndNotItsLongestAxis()
    {
        // A 3-4-5 move: the distance travelled is the straight line between the two points.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X0 Y0 Z0", "G1 X3 Y4 Z0");

        ToolpathMotion.LengthOf(geometry, ToolpathMoveType.Cut).Should().BeApproximately(5d, 1e-6);
    }

    [Fact]
    public void LengthOf_WithoutMoves_IsZero()
    {
        ToolpathMotion.LengthOf(ToolpathGeometry.Empty, ToolpathMoveType.Cut).Should().Be(0d);
    }
}
