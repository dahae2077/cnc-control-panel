using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins where a program leaves the machine's travel: which moves are named, that an envelope nobody has
/// reported flags nothing, and that the box the viewer draws is read on X, Y and Z alone.
/// </summary>
public class TravelLimitsTests
{
    [Fact]
    public void AnUnknownEnvelope_ReportsNothing()
    {
        ToolpathGeometry geometry = Moves(("G0", -5d, 0d, 0d), ("G1", 500d, 500d, 500d));

        TravelLimits.Overruns(geometry, null).Should().BeEmpty();
        TravelLimits.Overruns(geometry, new GcodeBoundingBox()).Should().BeEmpty(
            "a box that was never concluded is not a machine's travel");
        TravelLimits.IsKnown(null).Should().BeFalse();
        TravelLimits.IsKnown(new GcodeBoundingBox()).Should().BeFalse();
    }

    [Fact]
    public void AMoveInsideTheEnvelope_IsNotReported()
    {
        ToolpathGeometry geometry = Moves(("G0", 0d, 0d, 0d), ("G1", 10d, 10d, -1d));

        TravelLimits.Overruns(geometry, Envelope(20d, 20d, 5d)).Should().BeEmpty();
    }

    [Fact]
    public void AMoveWithAnEndpointOutside_IsReportedWithItsLineAndIndex()
    {
        // 0 → 10 → 40: the second move runs past the 20 mm the machine reaches on X.
        ToolpathGeometry geometry = Moves(("G0", 0d, 0d, 0d), ("G1", 10d, 0d, 0d), ("G1", 40d, 0d, 0d));

        IReadOnlyList<TravelOverrun> overruns = TravelLimits.Overruns(geometry, Envelope(20d, 20d, 5d));

        overruns.Should().ContainSingle();
        overruns[0].SegmentIndex.Should().Be(1);
        overruns[0].LineNumber.Should().Be(geometry.LineNumbers[1]);
        overruns[0].MoveType.Should().Be(ToolpathMoveType.Cut);
        overruns[0].Position.X.Should().Be(10d, "the move is named where it starts");
    }

    [Fact]
    public void EveryMoveOutside_IsReportedInProgramOrder()
    {
        ToolpathGeometry geometry = Moves(("G0", 100d, 0d, 0d), ("G1", 120d, 0d, 0d), ("G1", 130d, 0d, 0d));

        IReadOnlyList<TravelOverrun> overruns = TravelLimits.Overruns(geometry, Envelope(20d, 20d, 5d));

        overruns.Should().HaveCount(2, "three points make two moves, and both of them run past the travel");
        overruns.Select(overrun => overrun.SegmentIndex).Should().BeInAscendingOrder();
    }

    [Fact]
    public void AnEmptyToolpath_ReportsNothing()
    {
        TravelLimits.Overruns(ToolpathGeometry.Empty, Envelope(20d, 20d, 5d)).Should().BeEmpty();
    }

    [Fact]
    public void IsOutside_ReadsOnlyTheThreeAxesTheBoxStandsFor()
    {
        // The envelope's other axes are left at whatever the box was built with; they must not be read.
        GcodeBoundingBox envelope = Envelope(20d, 20d, 5d);

        TravelLimits.IsOutside(envelope, new Point3D(10d, 10d, 0d)).Should().BeFalse();
        TravelLimits.IsOutside(envelope, new Point3D(-1d, 10d, 0d)).Should().BeTrue();
        TravelLimits.IsOutside(envelope, new Point3D(10d, 21d, 0d)).Should().BeTrue();
        TravelLimits.IsOutside(envelope, new Point3D(10d, 10d, -6d)).Should().BeTrue();
    }

    [Fact]
    public void APointOnTheEnvelope_CountsAsReachable()
    {
        GcodeBoundingBox envelope = Envelope(20d, 20d, 5d);

        TravelLimits.IsOutside(envelope, new Point3D(0d, 0d, 0d)).Should().BeFalse();
        TravelLimits.IsOutside(envelope, new Point3D(20d, 20d, -5d)).Should().BeFalse(
            "the corner the machine reaches is part of the travel, not outside it");
    }

    /// <summary>The travel a machine of the given size reaches, under Grbl's front-left origin.</summary>
    private static GcodeBoundingBox Envelope(double x, double y, double z)
    {
        var envelope = new GcodeBoundingBox();

        envelope.AddPoint(new Point3D(0d, 0d, -z));
        envelope.AddPoint(new Point3D(x, y, 0d));
        envelope.Conclude();

        return envelope;
    }

    /// <summary>
    /// The moves that leave the machine's travel reach the projection the renderer draws from, which is
    /// what puts them in the alarm colour over the path.
    /// </summary>
    [Fact]
    public void AProjectedToolpath_MarksTheMovesThatLeaveTheTravel()
    {
        ToolpathGeometry geometry = Moves(("G0", 0d, 0d, 0d), ("G1", 10d, 0d, 0d), ("G1", 40d, 0d, 0d));
        var viewport = new ViewportSize(800d, 600d);
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);
        camera.FitToBox(geometry.Bounds, viewport);

        var projection = new ToolpathProjection();
        ToolpathProjector.Project(geometry, camera, viewport, 0, projection, envelope: Envelope(20d, 20d, 5d));

        projection.CutLength.Should().Be(4, "the one cutting move the program makes is drawn");
        projection.OutsideLength.Should().Be(4, "and it is marked, because it runs past the travel");
    }

    [Fact]
    public void AProjectedToolpath_WithoutTravel_MarksNothing()
    {
        ToolpathGeometry geometry = Moves(("G0", 0d, 0d, 0d), ("G1", 500d, 0d, 0d));
        var viewport = new ViewportSize(800d, 600d);
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);
        camera.FitToBox(geometry.Bounds, viewport);

        var projection = new ToolpathProjection();
        ToolpathProjector.Project(geometry, camera, viewport, 0, projection);

        projection.OutsideLength.Should().Be(0, "a machine nobody has measured has no travel to leave");
    }

    /// <summary>A toolpath of cutting moves between the given points, one per program line from 10 up.</summary>
    private static ToolpathGeometry Moves(params (string Word, double X, double Y, double Z)[] points)
    {
        int moves = Math.Max(0, points.Length - 1);
        var segments = new float[moves * ToolpathGeometry.FloatsPerSegment];
        var kinds = new byte[moves];
        var lines = new uint[moves];
        var bounds = new GcodeBoundingBox();

        for (int index = 0; index < moves; index++)
        {
            int offset = index * ToolpathGeometry.FloatsPerSegment;

            segments[offset] = (float)points[index].X;
            segments[offset + 1] = (float)points[index].Y;
            segments[offset + 2] = (float)points[index].Z;
            segments[offset + 3] = (float)points[index + 1].X;
            segments[offset + 4] = (float)points[index + 1].Y;
            segments[offset + 5] = (float)points[index + 1].Z;

            kinds[index] = (byte)(points[index].Word == "G0" ? ToolpathMoveType.Rapid : ToolpathMoveType.Cut);
            lines[index] = (uint)(10 + index);
        }

        foreach ((string _, double x, double y, double z) in points)
            bounds.AddPoint(new Point3D(x, y, z));

        bounds.Conclude();

        return new ToolpathGeometry(segments, kinds, lines, bounds);
    }
}
