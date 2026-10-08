using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins the arithmetic of a taken measurement: the axis deltas, the straight-line distance, and that an
/// open one — an anchor with no second point — is a state and not a half-built value.
/// </summary>
public class ViewerMeasurementTests
{
    [Fact]
    public void AnOpenMeasurement_HasNoDistance()
    {
        var measurement = new ViewerMeasurement(new Point3D(1d, 2d, 3d), End: null);

        measurement.IsComplete.Should().BeFalse();
        measurement.Distance.Should().Be(0d);
        measurement.DistanceX.Should().Be(0d);
        measurement.DistanceY.Should().Be(0d);
        measurement.DistanceZ.Should().Be(0d);
    }

    [Fact]
    public void ACompleteMeasurement_ReportsTheAxisDeltasAndTheStraightLineDistance()
    {
        // A 3-4-5 triangle in the XY plane: the deltas are the legs and the distance the hypotenuse,
        // which is the whole point of reporting both.
        var measurement = new ViewerMeasurement(new Point3D(1d, 2d, 3d), new Point3D(4d, 6d, 3d));

        measurement.IsComplete.Should().BeTrue();
        measurement.DistanceX.Should().Be(3d);
        measurement.DistanceY.Should().Be(4d);
        measurement.DistanceZ.Should().Be(0d);
        measurement.Distance.Should().BeApproximately(5d, 1e-9d);
    }

    [Fact]
    public void ACompleteMeasurement_CountsDepthInTheStraightLineDistance()
    {
        var measurement = new ViewerMeasurement(new Point3D(0d, 0d, -5d), new Point3D(0d, 0d, 0d));

        measurement.DistanceZ.Should().Be(5d);
        measurement.Distance.Should().BeApproximately(5d, 1e-9d,
            "on a lathe the depth is the distance the operator came in by");
    }

    [Fact]
    public void MeasuredTo_TakesTheGivenPointAsTheEndAndLeavesTheAnchorAlone()
    {
        var measurement = new ViewerMeasurement(new Point3D(1d, 2d, 3d), End: null);

        ViewerMeasurement live = measurement.MeasuredTo(new Point3D(4d, 2d, 3d));

        live.Start.Should().Be(measurement.Start);
        live.DistanceX.Should().Be(3d);
        measurement.IsComplete.Should().BeFalse("the measurement it came from is unchanged");
    }
}
