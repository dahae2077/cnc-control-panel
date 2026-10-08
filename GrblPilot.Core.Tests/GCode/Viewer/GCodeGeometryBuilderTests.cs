using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Machine;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins the token stream -> toolpath geometry step: the viewer's colouring (cut/rapid/retract),
/// the minimum-distance filter, curve subdivision, units, bounds, and the executed-line
/// indexing the progress highlight depends on.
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
    public void CannedCycle_Moves_ChainWithoutGaps()
    {
        // Decomposed moves used to be reported with Start equal to End, because the start was
        // read from the machine position after the move had already been applied.
        List<RunAction> actions = Run("G81 X20 Y10 Z-5 R1");

        actions.Should().NotBeEmpty();
        actions[0].Start.Should().Be(new Point3D(0, 0, 0));

        for (int i = 1; i < actions.Count; i++)
            actions[i].Start.Should().Be(actions[i - 1].End, "each move continues where the last ended");

        actions.Should().OnlyContain(a =>
            a.Start.X != a.End.X || a.Start.Y != a.End.Y || a.Start.Z != a.End.Z);
    }

    [Fact]
    public void Arc_IsSubdividedIntoManySegments()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G2 X10 Y0 I5 J0");

        geometry.SegmentCount.Should().BeGreaterThan(1);
        geometry.CountOf(ToolpathMoveType.Cut).Should().Be(geometry.SegmentCount);
        geometry.StartOf(0).Should().Be(new Point3D(0, 0, 0));
        geometry.EndOf(geometry.SegmentCount - 1).Should().Be(new Point3D(10, 0, 0));
    }

    [Fact]
    public void Arc_KeepsEverySubdividedPointOnTheProgrammedRadius()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G2 X10 Y0 I5 J0");

        for (int i = 0; i < geometry.SegmentCount; i++)
        {
            Point3D point = geometry.EndOf(i);
            double radius = Math.Sqrt(Math.Pow(point.X - 5d, 2) + Math.Pow(point.Y, 2));

            radius.Should().BeApproximately(5d, 1e-3, "arc points must stay on the programmed radius");
        }
    }

    [Fact]
    public void Arc_FollowsTheActiveWorkOffset()
    {
        // G92 X0 puts the machine 10mm right of the program origin, so an arc programmed around
        // (5, 0) is cut around (15, 0) — like the straight moves before and after it.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10", "G92 X0", "G2 X10 Y0 I5 J0");

        for (int i = 0; i < geometry.SegmentCount; i++)
        {
            Point3D point = geometry.EndOf(i);
            double radius = Math.Sqrt(Math.Pow(point.X - 15d, 2) + Math.Pow(point.Y, 2));

            radius.Should().BeApproximately(5d, 1e-3);
        }

        geometry.EndOf(geometry.SegmentCount - 1).X.Should().BeApproximately(20d, 1e-4);
        geometry.EndOf(geometry.SegmentCount - 1).Y.Should().BeApproximately(0d, 1e-4);
    }

    [Fact]
    public void Arc_InTheXZPlane_StaysOnTheProgrammedRadius()
    {
        // G18 selects the XZ plane: the centre is named with I (X) and K (Z), and Y is the axis
        // the plane does not contain.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G18", "G2 X5 Z5 I0 K5");

        geometry.SegmentCount.Should().BeGreaterThan(1);

        Point3D last = geometry.EndOf(geometry.SegmentCount - 1);
        last.X.Should().BeApproximately(5d, 1e-4);
        last.Z.Should().BeApproximately(5d, 1e-4);
        last.Y.Should().BeApproximately(0d, 1e-9, "an XZ arc must not move the out-of-plane axis");

        for (int i = 0; i < geometry.SegmentCount; i++)
        {
            Point3D point = geometry.EndOf(i);
            double radius = Math.Sqrt(Math.Pow(point.X, 2) + Math.Pow(point.Z - 5d, 2));

            radius.Should().BeApproximately(5d, 1e-3);
        }
    }

    [Fact]
    public void Arc_InTheYZPlane_StaysOnTheProgrammedRadius()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G19", "G2 Y-5 Z5 J0 K5");

        geometry.SegmentCount.Should().BeGreaterThan(1);

        Point3D last = geometry.EndOf(geometry.SegmentCount - 1);
        last.X.Should().BeApproximately(0d, 1e-9, "a YZ arc must not move the out-of-plane axis");
        last.Y.Should().BeApproximately(-5d, 1e-4);
        last.Z.Should().BeApproximately(5d, 1e-4);

        for (int i = 0; i < geometry.SegmentCount; i++)
        {
            Point3D point = geometry.EndOf(i);
            double radius = Math.Sqrt(Math.Pow(point.Y, 2) + Math.Pow(point.Z - 5d, 2));

            radius.Should().BeApproximately(5d, 1e-3);
        }
    }

    [Fact]
    public void Arc_InTheXZPlane_InterpolatesTheOutOfPlaneAxis()
    {
        // A helical XZ arc: the Y word is a move along the axis the plane does not contain, so
        // it climbs steadily from the start to the programmed value.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G18", "G2 X5 Z5 Y2 I0 K5");

        geometry.StartOf(0).Y.Should().BeApproximately(0d, 1e-9);
        geometry.EndOf(geometry.SegmentCount - 1).Y.Should().BeApproximately(2d, 1e-4);
    }

    [Fact]
    public void Arc_WithARadiusWord_StaysOnTheProgrammedRadius()
    {
        // G2 X.. Y.. R..: the centre comes from the radius, not from I/J. Here (0,0) to (10,10)
        // with R10 turns about (10,0).
        ToolpathGeometry geometry = ViewerTestSupport.Build("G2 X10 Y10 R10");

        geometry.SegmentCount.Should().BeGreaterThan(1);

        Point3D last = geometry.EndOf(geometry.SegmentCount - 1);
        last.X.Should().BeApproximately(10d, 1e-4);
        last.Y.Should().BeApproximately(10d, 1e-4);

        for (int i = 0; i < geometry.SegmentCount; i++)
        {
            Point3D point = geometry.EndOf(i);
            double radius = Math.Sqrt(Math.Pow(point.X - 10d, 2) + Math.Pow(point.Y, 2));

            radius.Should().BeApproximately(10d, 1e-3);
        }
    }

    [Fact]
    public void Arc_WithARadiusWord_InTheXZPlane_StaysOnTheProgrammedRadius()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G18", "G2 X5 Z5 R5");

        geometry.SegmentCount.Should().BeGreaterThan(1);

        Point3D last = geometry.EndOf(geometry.SegmentCount - 1);
        last.X.Should().BeApproximately(5d, 1e-4);
        last.Z.Should().BeApproximately(5d, 1e-4);
        last.Y.Should().BeApproximately(0d, 1e-9);

        for (int i = 0; i < geometry.SegmentCount; i++)
        {
            Point3D point = geometry.EndOf(i);
            double radius = Math.Sqrt(Math.Pow(point.X, 2) + Math.Pow(point.Z - 5d, 2));

            radius.Should().BeApproximately(5d, 1e-3);
        }
    }

    [Fact]
    public void DefaultArcResolution_KeepsAFullCircleRound()
    {
        // The default is a 0.01mm chord tolerance. As a point count it used to be 10, which
        // turned every circle into a decagon.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G2 X0 Y0 I0 J50");

        geometry.SegmentCount.Should().BeGreaterThan(100, "a 50mm circle must not be faceted");
    }

    [Fact]
    public void ArcResolution_AboveOne_IsInterpretedAsPointsPerRevolution()
    {
        var config = new GCodeViewerConfig { ArcResolution = 8d };

        ToolpathGeometry geometry = ViewerTestSupport.Build(config, "G2 X0 Y0 I0 J50");

        geometry.SegmentCount.Should().Be(8);
    }

    [Fact]
    public void Arc_WithAnImpossibleRadius_DoesNotPoisonTheToolpath()
    {
        // Ends 10mm apart cannot be joined by a 1mm radius. A control rejects the block; the
        // viewer must not answer with NaN points, which would take the whole viewport with them.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G2 X10 Y0 R1");

        geometry.SegmentCount.Should().Be(1);
        geometry.Bounds.Min[0].Should().Be(0d);
        geometry.Bounds.Max[0].Should().Be(10d);
        geometry.EndOf(geometry.SegmentCount - 1).X.Should().BeApproximately(10d, 1e-4);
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
    public void MinDistance_IsComparedInMillimetres_ForAnInchProgram()
    {
        var config = new GCodeViewerConfig { MinDistance = 25.4d };   // one inch

        ToolpathGeometry geometry = ViewerTestSupport.Build(config, "G20", "G1 X1", "G1 X1.5");

        geometry.SegmentCount.Should().Be(1, "half an inch is 12.7mm, below the configured spacing");
    }

    [Fact]
    public void InchProgram_GeometryIsReportedInMillimetres()
    {
        ToolpathGeometry inch = ViewerTestSupport.Build("G20", "G1 X1 Y0.5");
        ToolpathGeometry millimetre = ViewerTestSupport.Build("G21", "G1 X25.4 Y12.7");

        inch.EndOf(0).X.Should().BeApproximately(millimetre.EndOf(0).X, 1e-3);
        inch.EndOf(0).Y.Should().BeApproximately(millimetre.EndOf(0).Y, 1e-3);
        inch.Bounds.Max[0].Should().BeApproximately(25.4, 1e-3);
        inch.Bounds.Max[1].Should().BeApproximately(12.7, 1e-3);
    }

    [Fact]
    public void RunAction_CarriesTheProgramUnitFactor()
    {
        RunAction inch = Run("G20", "G1 X1").Single(a => a.Token.Command == Commands.G1);

        inch.UnitFactor.Should().Be(25.4d);
    }

    [Fact]
    public void ModalBlock_AwayFromTheOrigin_DoesNotReportAMoveToTheOrigin()
    {
        // A block that only changes modal state leaves the position alone, but its end point
        // used to default to (0, 0, 0): away from the origin that read as a move back to zero.
        Run("G0 X10 Y10", "G90", "G92 X0", "F100").Should().HaveCount(1);
    }

    [Fact]
    public void ModalBlocks_AreNotReportedAsMoves()
    {
        Run("G80", "G50", "G69", "G90", "G21").Should().BeEmpty();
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
    public void LineNumbers_AscendSoALineCanBeMappedOntoThePath()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G1 X10", "G1 X20", "G1 X30");

        // One segment per move here, so the mapping is the identity: segment i came from line i+1.
        geometry.LineNumbers.Should().BeInAscendingOrder();
        geometry.LineNumbers.Should().HaveCount(3);
        geometry.LineNumbers[0].Should().Be(1);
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
    public void WorkOffsetsFromTheMachine_PlaceTheProgramInTheMachineFrame()
    {
        // The offsets the controller reports (its $# response) decide where the program sits.
        var offsets = new WorkOffsetSource();
        offsets.SetOffset(1, new Point3D(100d, 50d, -10d));   // G54
        IGCodeGeometryBuilder builder = ViewerTestSupport.CreateBuilder(offsets);

        ToolpathGeometry geometry = builder.Build(
            ViewerTestSupport.Parse("G0 X0 Y0 Z0", "G1 X10 Y0 Z0"),
            new GCodeViewerConfig());

        geometry.Bounds.Max[0].Should().BeApproximately(110d, 1e-4);
        geometry.Bounds.Max[1].Should().BeApproximately(50d, 1e-4);
        geometry.Bounds.Min[2].Should().BeApproximately(-10d, 1e-4);
    }

    [Fact]
    public void WithoutMachineOffsets_TheProgramStaysAtTheOrigin()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X0 Y0", "G1 X10 Y0");

        geometry.Bounds.Min[0].Should().Be(0d);
        geometry.Bounds.Max[0].Should().Be(10d);
    }

    [Fact]
    public void ToolLengthsFromTheTable_PlaceThePathWhereTheMachineWillCut()
    {
        // The controller reports its work offsets but not its tool table, so a program's G43 H…
        // is only resolvable from the operator's table — and it has to reach the emulator the
        // same way the work offsets do.
        var tools = Substitute.For<IToolLengthSource>();
        tools.GetToolLengths().Returns(new Dictionary<int, double> { [1] = -10d });

        IGCodeGeometryBuilder builder = ViewerTestSupport.CreateBuilder(toolLengths: tools);

        ToolpathGeometry geometry = builder.Build(
            ViewerTestSupport.Parse("G43 H1", "G1 Z-5 F100"),
            new GCodeViewerConfig());

        geometry.EndOf(geometry.SegmentCount - 1).Z.Should().BeApproximately(-15d, 1e-4,
            "program Z-5 with a -10 tool length");
    }

    [Fact]
    public void AnActiveG92Offset_PlacesTheProgramWhereTheMachineWillCutIt()
    {
        // The operator zeroed the axes with G92, so the program's origin moved with it: a
        // program drawn around the program origin would sit that far off from the cut.
        var machine = new MachineState();
        machine.SetG92Offset(new Point6D { X = 10d, Y = -5d });
        IGCodeGeometryBuilder builder = ViewerTestSupport.CreateBuilder(machine: machine);

        ToolpathGeometry geometry = builder.Build(
            ViewerTestSupport.Parse("G0 X0 Y0", "G1 X20 Y0"),
            new GCodeViewerConfig());

        geometry.Bounds.Max[0].Should().BeApproximately(30d, 1e-4, "program X20 plus the 10mm G92");
        geometry.Bounds.Min[1].Should().BeApproximately(-5d, 1e-4);
    }

    /// <summary>Run blocks through a fresh emulator and force the lazy walk.</summary>
    private static List<RunAction> Run(params string[] blocks)
    {
        var emulator = new GCodeEmulator();
        emulator.SetStartPosition(new Point3D(0, 0, 0));
        return emulator.Execute(ViewerTestSupport.Parse(blocks)).ToList();
    }
}
