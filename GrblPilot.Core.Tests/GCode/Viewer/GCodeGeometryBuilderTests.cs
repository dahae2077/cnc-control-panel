using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins the token stream -> toolpath geometry step: the viewer's colouring (cut/rapid/retract),
/// the minimum-distance filter, arc tessellation, bounds, and the executed-line indexing the
/// progress highlight depends on.
/// </summary>
public class GCodeGeometryBuilderTests
{
    [Fact]
    public void CutMove_ProducesOneSegmentFromThePreviousPosition()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G1 X10");

        geometry.SegmentCount.Should().Be(1);
        geometry.CountOf(ToolpathMoveType.Cut).Should().Be(1);
        geometry.StartOf(0).Should().Be(new Point3D(0, 0, 0));
        geometry.EndOf(0).Should().Be(new Point3D(10, 0, 0));
    }

    [Fact]
    public void RapidMove_IsClassifiedAsRapid()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10", "G1 X20");

        geometry.CountOf(ToolpathMoveType.Rapid).Should().Be(1);
        geometry.CountOf(ToolpathMoveType.Cut).Should().Be(1);
        geometry.StartOf(0).Should().Be(new Point3D(0, 0, 0));
        geometry.EndOf(0).Should().Be(new Point3D(10, 0, 0));
        geometry.StartOf(1).Should().Be(new Point3D(10, 0, 0));
        geometry.EndOf(1).Should().Be(new Point3D(20, 0, 0));
    }

    [Fact]
    public void CannedCycle_DecomposesIntoRapidCutAndRetract()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G81 X20 Y10 Z-5 R1");

        geometry.CountOf(ToolpathMoveType.Rapid).Should().Be(2);   // to XY, then to the R plane
        geometry.CountOf(ToolpathMoveType.Cut).Should().Be(1);     // to the Z depth
        geometry.CountOf(ToolpathMoveType.Retract).Should().Be(1); // back out

        geometry.EndOf(geometry.SegmentCount - 1).Z.Should().Be(0d);
    }

    [Fact]
    public void Arc_IsTessellatedInsteadOfDrawnAsOneChord()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G2 X10 Y0 I5 J0");

        geometry.SegmentCount.Should().BeGreaterThan(1);
        geometry.CountOf(ToolpathMoveType.Cut).Should().Be(geometry.SegmentCount);
        geometry.StartOf(0).Should().Be(new Point3D(0, 0, 0));
        geometry.EndOf(geometry.SegmentCount - 1).Should().Be(new Point3D(10, 0, 0));
    }

    [Fact]
    public void Arc_KeepsEveryTessellatedPointOnTheProgrammedRadius()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G2 X10 Y0 I5 J0");

        for (int i = 0; i < geometry.SegmentCount; i++)
        {
            Point3D point = geometry.EndOf(i);
            double radius = Math.Sqrt(Math.Pow(point.X - 5d, 2) + Math.Pow(point.Y, 2));

            radius.Should().BeApproximately(5d, 1e-6, "arc points must stay on the programmed radius");
        }
    }

    [Fact]
    public void MinDistance_DropsCutPointsThatAreTooCloseTogether()
    {
        var config = new GCodeViewerConfig { MinDistance = 1d };

        ToolpathGeometry geometry = ViewerTestSupport.Build(config, "G1 X10", "G1 X10.5", "G1 X11");

        geometry.SegmentCount.Should().Be(2);
        geometry.EndOf(0).X.Should().Be(10d);
        geometry.EndOf(1).X.Should().Be(11d, "the skipped point must not move the reference point");
    }

    [Fact]
    public void MinDistance_DoesNotApplyToRapidMoves()
    {
        var config = new GCodeViewerConfig { MinDistance = 5d };

        ToolpathGeometry geometry = ViewerTestSupport.Build(config, "G0 X1", "G0 X2");

        geometry.CountOf(ToolpathMoveType.Rapid).Should().Be(2);
    }

    [Fact]
    public void ZeroLengthMoves_AreNeverEmitted()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G1 X10", "G1 X10", "G1 X10 Y0");

        geometry.SegmentCount.Should().Be(1);
    }

    [Fact]
    public void ProgramWithoutMotion_HasNoSegments()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("(just a comment)", "M3", "S1000", "F250");

        geometry.IsEmpty.Should().BeTrue();
        geometry.Bounds.Min[0].Should().Be(0d);
        geometry.Bounds.Max[0].Should().Be(0d);
    }

    [Fact]
    public void EmptyTokenList_ReturnsTheEmptyGeometry()
    {
        IGCodeGeometryBuilder builder = ViewerTestSupport.CreateBuilder();

        ToolpathGeometry geometry = builder.Build([], new GCodeViewerConfig());

        geometry.IsEmpty.Should().BeTrue();
        geometry.Segments.Should().BeEmpty();
    }

    [Fact]
    public void Bounds_CoverEveryKeptEndpoint()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Y20", "G1 X-5 Y5 Z-3");

        geometry.Bounds.Min[0].Should().Be(-5d);
        geometry.Bounds.Max[0].Should().Be(10d);
        geometry.Bounds.Min[1].Should().Be(0d);
        geometry.Bounds.Max[1].Should().Be(20d);
        geometry.Bounds.Min[2].Should().Be(-3d);
        geometry.Bounds.Max[2].Should().Be(0d);
    }

    [Fact]
    public void LineNumbers_AscendSoExecutedProgressCanBeFoundBySearch()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G1 X10", "G1 X20", "G1 X30");

        geometry.LineNumbers.Should().BeInAscendingOrder();
        geometry.ExecutedSegmentCount(0).Should().Be(0);
        geometry.ExecutedSegmentCount(geometry.LineNumbers[0]).Should().Be(1);
        geometry.ExecutedSegmentCount(geometry.LineNumbers[^1]).Should().Be(3);
        geometry.ExecutedSegmentCount(uint.MaxValue).Should().Be(3);
    }

    [Fact]
    public void BuildingTheSameTokensTwice_GivesTheSameGeometry()
    {
        // Arcs cache their centre on the token, so a second build must not be influenced by
        // the first one.
        var tokens = ViewerTestSupport.Parse("G2 X10 Y0 I5 J0");
        IGCodeGeometryBuilder builder = ViewerTestSupport.CreateBuilder();

        ToolpathGeometry first = builder.Build(tokens, new GCodeViewerConfig());
        ToolpathGeometry second = builder.Build(tokens, new GCodeViewerConfig());

        second.SegmentCount.Should().Be(first.SegmentCount);
        second.EndOf(second.SegmentCount - 1).Should().Be(first.EndOf(first.SegmentCount - 1));
    }

    [Fact]
    public void RunAction_CarriesTheModalPlaneAndDistanceModeForTessellation()
    {
        var emulator = new GCodeEmulator();
        emulator.SetStartPosition(new Point3D(0, 0, 0));

        RunAction arc = emulator.Execute(ViewerTestSupport.Parse("G18", "G91", "G2 X5 Y0 I0 J5"))
            .First(action => action.Token is GCArc);

        arc.Plane.Should().Be(Plane.XZ);
        arc.IsRelative.Should().BeTrue();
    }
}
