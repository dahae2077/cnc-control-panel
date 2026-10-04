using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// The viewer shows the tool travelling along the move it has already sent, because a controller
/// answers a long cut only when it is done with it. These pin the estimate: how long a move takes
/// and where on it the tool is at a given moment.
/// </summary>
public class ToolpathMotionTests
{
    [Fact]
    public void Duration_ComesFromTheDistanceAndTheFeedRate()
    {
        // 60 mm at 600 mm/min is six seconds.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G1 X60 F600");

        geometry.SegmentCount.Should().Be(1);
        geometry.DurationOf(0).Should().BeApproximately(6d, 1e-3);
    }

    [Fact]
    public void Duration_OfAnInchProgram_IsStillInSeconds()
    {
        // G20: two inches at 10 inches per minute = 50.8 mm at 254 mm/min = 12 seconds.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G20", "G1 X2 F10");

        geometry.EndOf(0).X.Should().BeApproximately(50.8d, 1e-3, "the geometry is in millimetres");
        geometry.DurationOf(0).Should().BeApproximately(12d, 1e-2,
            $"a 50.8 mm move at 10 in/min (254 mm/min); feed seen = {Encode(geometry)}");

        static string Encode(ToolpathGeometry g) => $"End={g.EndOf(0).X}, duration={g.DurationOf(0)}";
    }

    [Fact]
    public void Duration_WithNoFeedRate_FallsBackToTheRapidRate()
    {
        // A rapid has no F word, and neither has a program that never programmed one.
        ToolpathGeometry rapid = ViewerTestSupport.Build("G0 X60");
        ToolpathGeometry noFeed = ViewerTestSupport.Build("G1 X60");

        rapid.DurationOf(0).Should().BeApproximately(1.2d, 1e-3, "60 mm at the nominal 3000 mm/min");
        noFeed.DurationOf(0).Should().BeGreaterThan(0d);
        noFeed.DurationOf(0).Should().Be(rapid.DurationOf(0));
    }

    [Fact]
    public void PositionAt_WalksAlongTheMove()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G1 X60 F600");

        Point3D start = ToolpathMotion.PositionAt(geometry, 0, 0d);
        Point3D middle = ToolpathMotion.PositionAt(geometry, 0, 3d);
        Point3D end = ToolpathMotion.PositionAt(geometry, 0, 6d);

        start.X.Should().BeApproximately(0d, 1e-3);
        middle.X.Should().BeApproximately(30d, 1e-3, "half the time is half the move");
        end.X.Should().BeApproximately(60d, 1e-3);
    }

    [Fact]
    public void PositionAt_AfterTheMove_StaysAtItsEnd()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G1 X60 F600");

        ToolpathMotion.PositionAt(geometry, 0, 600d).X.Should().BeApproximately(60d, 1e-3);
    }

    [Fact]
    public void PositionAt_WithoutTiming_ReportsTheEndOfTheMove()
    {
        // A geometry built by hand (no durations) has nothing to animate: the move is over.
        var geometry = new ToolpathGeometry(
            [0f, 0f, 0f, 10f, 0f, 0f],
            [(byte)ToolpathMoveType.Cut],
            [1u],
            new GcodeBoundingBox());

        geometry.DurationOf(0).Should().Be(0d);
        ToolpathMotion.PositionAt(geometry, 0, 0d).X.Should().Be(10d);
    }

    [Fact]
    public void PositionAt_ForAnEmptyToolpath_IsTheOrigin()
    {
        Point3D position = ToolpathMotion.PositionAt(ToolpathGeometry.Empty, 0, 1d);

        position.X.Should().Be(0d);
        position.Y.Should().Be(0d);
        position.Z.Should().Be(0d);
    }

    [Fact]
    public void PositionAt_ClampsAnIndexOutsideTheToolpath()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G1 X60 F600");

        ToolpathMotion.PositionAt(geometry, 42, 0d).X.Should().BeApproximately(0d, 1e-3);
        ToolpathMotion.PositionAt(geometry, -5, 0d).X.Should().BeApproximately(0d, 1e-3);
    }

    [Fact]
    public void PositionOnSegment_InterpolatesAllThreeAxes()
    {
        var start = new Point3D(0d, 10d, -5d);
        var end = new Point3D(20d, 0d, 5d);

        ToolpathMotion.PositionOnSegment(start, end, 0.5d)
            .Should().Be(new Point3D(10d, 5d, 0d));

        ToolpathMotion.PositionOnSegment(start, end, 2d)
            .Should().Be(end, "the estimate never runs past the move");
    }

    [Fact]
    public void Geometry_WithoutDurations_StillReportsOnePerSegment()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10", "G1 X20 F300");

        geometry.Durations.Length.Should().Be(geometry.SegmentCount);
    }
}
