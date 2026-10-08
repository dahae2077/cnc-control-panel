using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins the arithmetic of a taken measurement: what the picked points come to as a distance and as an
/// angle, and that a measurement short of its mode's points is a state and not a half-built value.
/// </summary>
public class ViewerMeasurementTests
{
    [Fact]
    public void AnEmptyMeasurement_AnswersNothing()
    {
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Distance);

        measurement.IsEmpty.Should().BeTrue();
        measurement.IsComplete.Should().BeFalse();
        measurement.Distance.Should().Be(0d);
        measurement.DistanceX.Should().Be(0d);
        measurement.DistanceY.Should().Be(0d);
        measurement.DistanceZ.Should().Be(0d);
        measurement.AngleDegrees.Should().BeNull();
    }

    [Fact]
    public void AStartedMeasurement_IsNotComplete()
    {
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Distance, [new Point3D(1d, 2d, 3d)]);

        measurement.IsEmpty.Should().BeFalse();
        measurement.IsComplete.Should().BeFalse(
            "the first point is an anchor to measure everything else against, not half a measurement");
        measurement.Start.Should().Be(new Point3D(1d, 2d, 3d));
        measurement.End.Should().BeNull();
    }

    [Fact]
    public void ADistanceMeasurement_ReportsTheAxisDeltasAndTheStraightLineDistance()
    {
        // A 3-4-5 triangle in the XY plane: the deltas are the legs and the distance the hypotenuse,
        // which is the whole point of reporting both.
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Distance,
            [new Point3D(1d, 2d, 3d), new Point3D(4d, 6d, 3d)]);

        measurement.IsComplete.Should().BeTrue();
        measurement.DistanceX.Should().Be(3d);
        measurement.DistanceY.Should().Be(4d);
        measurement.DistanceZ.Should().Be(0d);
        measurement.Distance.Should().BeApproximately(5d, 1e-9d);
        measurement.Lengths.Should().ContainSingle().Which.Should().BeApproximately(5d, 1e-9d);
        measurement.TotalLength.Should().BeApproximately(5d, 1e-9d);
        measurement.AngleDegrees.Should().BeNull("a distance has no vertex to read an angle at");
    }

    [Fact]
    public void ADistanceMeasurement_CountsDepthInTheStraightLineDistance()
    {
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Distance,
            [new Point3D(0d, 0d, -5d), new Point3D(0d, 0d, 0d)]);

        measurement.DistanceZ.Should().Be(5d);
        measurement.Distance.Should().BeApproximately(5d, 1e-9d,
            "on a lathe the depth is the distance the operator came in by");
    }

    [Fact]
    public void ADistanceMeasurement_NeedsTwoPointsAndNoMore()
    {
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Distance,
            [new Point3D(0d, 0d, 0d), new Point3D(10d, 0d, 0d), new Point3D(10d, 10d, 0d)]);

        measurement.IsComplete.Should().BeTrue();
        measurement.RequiredPoints.Should().Be(2);
        measurement.Distance.Should().BeApproximately(Math.Sqrt(200d), 1e-9d,
            "the distance is read from the first point picked to the last, whichever mode is set");
    }

    [Fact]
    public void AnAngleMeasurement_ReportsTheAngleAtThePointInTheMiddle()
    {
        // A right angle at the origin: one arm along −X and one along +Y.
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Angle,
            [new Point3D(-10d, 0d, 0d), new Point3D(0d, 0d, 0d), new Point3D(0d, 10d, 0d)]);

        measurement.RequiredPoints.Should().Be(3);
        measurement.IsComplete.Should().BeTrue();
        measurement.AngleDegrees.Should().BeApproximately(90d, 1e-9d);
        measurement.Lengths.Should().HaveCount(2);
        measurement.Lengths[0].Should().BeApproximately(10d, 1e-9d);
        measurement.Lengths[1].Should().BeApproximately(10d, 1e-9d);
        measurement.TotalLength.Should().BeApproximately(20d, 1e-9d);
    }

    [Fact]
    public void AnAngleMeasurement_ReportsTheAngleBetweenTheArmsWhicheverWayTheyRun()
    {
        // Both arms along +X: the angle is straight (0°), which is a reading and not "no angle".
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Angle,
            [new Point3D(10d, 0d, 0d), new Point3D(0d, 0d, 0d), new Point3D(10d, 0d, 0d)]);

        measurement.AngleDegrees.Should().BeApproximately(0d, 1e-9d);
    }

    [Fact]
    public void AnAngleMeasurement_ShortOfThreePointsHasNoAngle()
    {
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Angle,
            [new Point3D(-10d, 0d, 0d), new Point3D(0d, 0d, 0d)]);

        measurement.IsComplete.Should().BeFalse();
        measurement.AngleDegrees.Should().BeNull();
    }

    [Fact]
    public void AnAngleMeasurement_WithACollapsedArm_HasNoAngleToReport()
    {
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Angle,
            [new Point3D(0d, 0d, 0d), new Point3D(0d, 0d, 0d), new Point3D(10d, 0d, 0d)]);

        measurement.AngleDegrees.Should().BeNull(
            "two points in the same place have no direction, so no angle follows from them");
    }

    [Fact]
    public void Extended_PicksTheGivenPointAfterTheOnesItHolds()
    {
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Angle, [new Point3D(0d, 0d, 0d)]);

        ViewerMeasurement picked = measurement.Extended(new Point3D(10d, 0d, 0d));

        picked.Points.Should().Equal(new Point3D(0d, 0d, 0d), new Point3D(10d, 0d, 0d));
        measurement.Points.Should().ContainSingle("the measurement it came from is unchanged");
    }

    [Fact]
    public void Preview_ReadsTheMeasurementAgainstThePointUnderThePointer()
    {
        var measurement = new ViewerMeasurement(ViewerMeasureMode.Distance, [new Point3D(1d, 2d, 3d)]);

        ViewerMeasurement live = measurement.Preview(new Point3D(4d, 2d, 3d));

        live.Start.Should().Be(measurement.Start);
        live.DistanceX.Should().Be(3d);
        measurement.IsComplete.Should().BeFalse("the measurement it came from is unchanged");
    }

    [Fact]
    public void Preview_OnACompleteMeasurement_LeavesItAlone()
    {
        ViewerMeasurement measurement = new(ViewerMeasureMode.Distance,
            [new Point3D(0d, 0d, 0d), new Point3D(10d, 0d, 0d)]);

        ViewerMeasurement live = measurement.Preview(new Point3D(500d, 0d, 0d));

        live.Distance.Should().BeApproximately(10d, 1e-9d,
            "a value that followed the pointer after it was taken is one the operator never confirmed");
    }

    [Fact]
    public void Summary_NamesTheDistanceAndTheAngle()
    {
        new ViewerMeasurement(ViewerMeasureMode.Distance, [new Point3D(0d, 0d, 0d), new Point3D(20d, 0d, 0d)])
            .Summary.Should().Be("d 20.000");

        new ViewerMeasurement(ViewerMeasureMode.Angle,
                [new Point3D(-10d, 0d, 0d), new Point3D(0d, 0d, 0d), new Point3D(0d, 10d, 0d)])
            .Summary.Should().Be("∠ 90.00°  (10.000 / 10.000)");
    }

    [Fact]
    public void Summary_OfAnUnfinishedMeasurement_CountsThePointsPicked()
    {
        new ViewerMeasurement(ViewerMeasureMode.Angle, [new Point3D(0d, 0d, 0d)])
            .Summary.Should().Be("∠ … (1/3 points)");

        new ViewerMeasurement(ViewerMeasureMode.Distance, [new Point3D(0d, 0d, 0d)])
            .Summary.Should().Be("d … (1/2 points)");
    }
}
