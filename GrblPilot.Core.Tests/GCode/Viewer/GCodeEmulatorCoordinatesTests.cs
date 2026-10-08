using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins the two coordinate systems the emulator keeps apart. A program position is what the
/// blocks name; a machine position is where the tool ends up after the work offset, G92, tool
/// length, G51 scaling and G68 rotation. Getting this wrong is what used to make an
/// unspecified axis drift, a work offset step the path, and a curve disagree with the straight
/// moves around it.
/// </summary>
public class GCodeEmulatorCoordinatesTests
{
    private static GCodeEmulator Emulator(params string[] blocks)
    {
        var emulator = new GCodeEmulator();
        emulator.SetStartPosition(new Point3D(0, 0, 0));
        return emulator;
    }

    private static List<RunAction> Run(GCodeEmulator emulator, params string[] blocks) =>
        emulator.Execute(ViewerTestSupport.Parse(blocks)).ToList();

    [Fact]
    public void UnprogrammedAxes_KeepTheirProgramValue_WhenAnOffsetIsActive()
    {
        // Every move used to add the offset to the axes the block did not mention, so a program
        // with a G92 offset drifted on Y at every single block.
        var emulator = Emulator();
        emulator.SetWorkOffset(1, new Point3D(10d, 20d, 0d));

        List<RunAction> moves = Run(emulator, "G0 X0 Y0", "G1 X5", "G1 X10", "G1 X15");

        moves.Should().HaveCount(4);
        moves.Should().OnlyContain(m => m.End.Y == 20d);
        moves[^1].End.X.Should().Be(25d, "program X15 plus the 10mm work offset");
    }

    [Fact]
    public void WorkCoordinateSystem_IsAppliedWhereTheProgramSelectsIt()
    {
        var emulator = Emulator();
        emulator.SetWorkOffset(1, new Point3D(100d, 0d, 0d));   // G54
        emulator.SetWorkOffset(2, new Point3D(200d, 0d, 0d));   // G55

        List<RunAction> moves = Run(emulator, "G0 X10", "G55", "G0 X10", "G54", "G0 X10");

        moves.Should().HaveCount(3);
        moves[0].End.X.Should().Be(110d, "G54 is the default coordinate system");
        moves[1].End.X.Should().Be(210d, "after G55 the same program point is 200mm out");
        moves[2].End.X.Should().Be(110d, "and back under G54");
    }

    [Fact]
    public void SelectingACoordinateSystem_DoesNotMoveTheTool()
    {
        var emulator = Emulator();
        emulator.SetWorkOffset(1, new Point3D(100d, 0d, 0d));
        emulator.SetWorkOffset(2, new Point3D(200d, 0d, 0d));

        List<RunAction> moves = Run(emulator, "G0 X10", "G55");

        moves.Should().HaveCount(1, "G55 only re-expresses the position, it is not a move");
    }

    [Fact]
    public void G92_ReReadsThePositionWithoutMovingTheTool()
    {
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G0 X10 Y5", "G92 X0 Y0", "G1 X5", "G1 Y5");

        moves.Should().HaveCount(3);
        moves[^2].End.X.Should().Be(15d, "after G92 the program reads 0 at machine X10");
        moves[^1].End.Y.Should().Be(10d, "and machine Y5 is program Y0");
    }

    [Fact]
    public void AnActiveG92Offset_ShiftsTheWholeProgram()
    {
        // The operator zeroed the axes with G92, so the program's origin is not the machine
        // origin any more: the program that runs next is cut that far away.
        var emulator = Emulator();
        emulator.SetG92Offset(new Point3D(10d, 0d, 0d));

        List<RunAction> moves = Run(emulator, "G0 X0 Y0", "G1 X5 Y0");

        moves[^1].End.X.Should().BeApproximately(15d, 1e-9);
    }

    [Fact]
    public void AG92BlockInTheProgram_ReplacesTheOffsetTheMachineAlreadyHad()
    {
        var emulator = Emulator();
        emulator.SetG92Offset(new Point3D(10d, 0d, 0d));

        // The tool sits at machine X10, which reads as program X0. G92 X100 re-reads that point
        // as X100, so the offset becomes 10 - 100 and a later move to program X0 goes to X-90.
        List<RunAction> moves = Run(emulator, "G0 X0 Y0", "G92 X100", "G1 X0");

        moves[^1].End.X.Should().BeApproximately(-90d, 1e-9);
    }

    [Fact]
    public void G92Point1_ClearsTheOffsetTheMachineHad()
    {
        var emulator = Emulator();
        emulator.SetG92Offset(new Point3D(10d, 0d, 0d));

        // G92.1 cancels the offset the machine had: the tool stays where it is (machine X0) and
        // the program reads machine coordinates again, so a block that only programs Y keeps X
        // at the real origin instead of the stale program value.
        List<RunAction> moves = Run(emulator, "G92.1", "G1 Y10");

        moves.Single().End.X.Should().BeApproximately(0d, 1e-9);
        moves.Single().End.Y.Should().BeApproximately(10d, 1e-9);
    }

    [Fact]
    public void CancellingG92_DoesNotMoveTheUntouchedAxes()
    {
        // G92.1 clears the offset without moving the tool, so the program position has to be
        // re-expressed in the frame the tool is in. It was left where the old offset put it, so
        // a block that programs only Y dragged X back to the stale value - the same "unspecified
        // axis drifts" failure the two frames exist to prevent.
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G0 X10 Y10", "G92 X0", "G92.1", "G1 Y20");

        moves[^1].End.X.Should().BeApproximately(10d, 1e-9);
        moves[^1].End.Y.Should().BeApproximately(20d, 1e-9);
    }

    [Fact]
    public void Rotation_RotatesTheProgramFrameAboutItsOrigin()
    {
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G68 R90", "G0 X10 Y0");

        moves.Single().End.X.Should().BeApproximately(0d, 1e-9);
        moves.Single().End.Y.Should().BeApproximately(10d, 1e-9);
    }

    [Fact]
    public void Rotation_AppliesToArcsToo()
    {
        // A rotation used to be applied to straight moves only, so an arc cut in a rotated
        // frame was drawn somewhere else entirely.
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G68 R90", "G2 X10 Y0 I5 J0");

        moves.Should().NotBeEmpty();
        moves[^1].End.X.Should().BeApproximately(0d, 1e-6);
        moves[^1].End.Y.Should().BeApproximately(10d, 1e-6);

        // Every subdivided point sits on the rotated circle around machine (0, 5).
        foreach (RunAction move in moves)
        {
            double radius = Math.Sqrt(Math.Pow(move.End.X, 2) + Math.Pow(move.End.Y - 5d, 2));
            radius.Should().BeApproximately(5d, 1e-3);
        }
    }

    [Fact]
    public void Rotation_InTheXZPlane_TurnsThatPlaneInstead()
    {
        // G18 selects XZ, so the turn is about that plane's normal (+Y): the tool at X20 with the
        // centre at X10 ends up at X10, Z-10 - ten millimetres from the centre, still in XZ.
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G18", "G68 X10 Z0 R90", "G0 X20 Z0");

        moves.Single().End.X.Should().BeApproximately(10d, 1e-9);
        moves.Single().End.Z.Should().BeApproximately(-10d, 1e-9);
        moves.Single().End.Y.Should().BeApproximately(0d, 1e-9);
    }

    [Fact]
    public void Rotation_InTheYZPlane_TurnsThatPlaneInstead()
    {
        // G19 selects YZ: about that plane's normal (+X), Y goes to Z.
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G19", "G68 Y0 Z0 R90", "G0 Y10 Z0");

        moves.Single().End.Y.Should().BeApproximately(0d, 1e-9);
        moves.Single().End.Z.Should().BeApproximately(10d, 1e-9);
        moves.Single().End.X.Should().BeApproximately(0d, 1e-9);
    }

    [Fact]
    public void Rotation_KeepsTurningInItsOwnPlane_WhenThePlaneChangesAfterwards()
    {
        // The plane is part of the rotation, not of the state the next block may change: a G17
        // after the G68 must not make the turn fall back to XY.
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G18", "G68 X10 Z0 R90", "G17", "G0 X20 Z0");

        moves.Single().End.X.Should().BeApproximately(10d, 1e-9);
        moves.Single().End.Z.Should().BeApproximately(-10d, 1e-9);
    }

    [Fact]
    public void Rotation_IsAboutTheCentreG68Names()
    {
        // G68 X.. Y.. R.. turns the frame about the point the block names, not about the
        // program origin: (20, 0) turned 90 degrees about (10, 0) is (10, 10).
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G68 X10 Y0 R90", "G0 X20 Y0");

        moves.Single().End.X.Should().BeApproximately(10d, 1e-9);
        moves.Single().End.Y.Should().BeApproximately(10d, 1e-9);
    }

    [Fact]
    public void Rotation_WithoutACentre_IsAboutTheCurrentPosition()
    {
        // Haas/FANUC: with no X/Y words the control turns about where the tool is.
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G0 X10 Y0", "G68 R90", "G0 X20 Y0");

        moves[^1].End.X.Should().BeApproximately(10d, 1e-9);
        moves[^1].End.Y.Should().BeApproximately(10d, 1e-9);
    }

    [Fact]
    public void RotationCentre_IsDroppedByG69()
    {
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G68 X10 Y0 R90", "G69", "G0 X20 Y0");

        moves.Single().End.X.Should().BeApproximately(20d, 1e-9);
        moves.Single().End.Y.Should().BeApproximately(0d, 1e-9);
    }

    [Fact]
    public void RotationCentre_IsInProgramCoordinates()
    {
        // The centre is named in the active work coordinate system, so a G54 offset moves both
        // the centre and the point being turned with it.
        var emulator = Emulator();
        emulator.SetWorkOffset(1, new Point3D(100d, 0d, 0d));

        List<RunAction> moves = Run(emulator, "G68 X10 Y0 R90", "G0 X20 Y0");

        moves.Single().End.X.Should().BeApproximately(110d, 1e-9);
        moves.Single().End.Y.Should().BeApproximately(10d, 1e-9);
    }

    [Fact]
    public void Scaling_ScalesTheProgramFrameAboutItsOrigin()
    {
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G51 X2 Y3", "G0 X10 Y10");

        moves.Single().End.X.Should().BeApproximately(20d, 1e-9);
        moves.Single().End.Y.Should().BeApproximately(30d, 1e-9);
    }

    [Fact]
    public void ScalingCancel_RestoresTheUnscaledFrame()
    {
        var emulator = Emulator();

        List<RunAction> moves = Run(emulator, "G51 X2", "G50", "G0 X10");

        moves.Single().End.X.Should().BeApproximately(10d, 1e-9);
    }

    [Fact]
    public void ScalingAndOffset_CombineInTheExpectedOrder()
    {
        var emulator = Emulator();
        emulator.SetWorkOffset(1, new Point3D(5d, 0d, 0d));

        List<RunAction> moves = Run(emulator, "G51 X2", "G0 X10");

        moves.Single().End.X.Should().BeApproximately(25d, 1e-9, "the frame scales, then the offset translates");
    }

    [Fact]
    public void StartPosition_SurvivesTheRunReset()
    {
        var emulator = new GCodeEmulator();
        emulator.SetStartPosition(new Point3D(100d, 50d, 10d));

        List<RunAction> moves = Run(emulator, "G0 X110");

        moves.Single().Start.Should().Be(new Point3D(100d, 50d, 10d));
        moves.Single().End.Should().Be(new Point3D(110d, 50d, 10d));
    }

    [Fact]
    public void SetWorkOffset_ForAnUnusedSystem_LeavesTheActiveOneAlone()
    {
        var emulator = Emulator();
        emulator.SetWorkOffset(1, new Point3D(10d, 0d, 0d));

        emulator.SetWorkOffset(3, new Point3D(999d, 0d, 0d));

        Run(emulator, "G0 X1").Single().End.X.Should().Be(11d);
    }

    [Fact]
    public void SetWorkOffset_ForTheActiveSystem_MovesTheFrame()
    {
        var emulator = Emulator();
        emulator.SetWorkOffset(1, new Point3D(10d, 0d, 0d));

        emulator.SetWorkOffset(1, new Point3D(30d, 0d, 0d));

        Run(emulator, "G0 X1").Single().End.X.Should().Be(31d);
    }

    [Fact]
    public void G59Point1Point2Point3_SelectTheirOwnWorkCoordinateSystems()
    {
        var emulator = Emulator();
        emulator.SetWorkOffset(7, new Point3D(100d, 0d, 0d));   // G59.1
        emulator.SetWorkOffset(8, new Point3D(200d, 0d, 0d));   // G59.2
        emulator.SetWorkOffset(9, new Point3D(300d, 0d, 0d));   // G59.3

        List<RunAction> moves = Run(emulator, "G59.1", "G0 X10", "G59.2", "G0 X10", "G59.3", "G0 X10");

        moves.Should().HaveCount(3, "selecting a coordinate system re-expresses the position, it is not a move");
        moves[0].End.X.Should().Be(110d, "G59.1 is the seventh system");
        moves[1].End.X.Should().Be(210d, "G59.2 is the eighth");
        moves[2].End.X.Should().Be(310d, "G59.3 is the ninth");
    }

    [Fact]
    public void SelectingG59Point1_LeavesTheOffsetOfTheSystemThatWasActive()
    {
        // A G59.1 block was ignored, so a program that selected it kept being drawn under G59.
        var emulator = Emulator();
        emulator.SetWorkOffset(6, new Point3D(100d, 0d, 0d));   // G59

        List<RunAction> moves = Run(emulator, "G59", "G59.1", "G0 X10");

        moves.Single().End.X.Should().Be(10d, "G59.1 has no reported offset, so the program sits at zero");
    }
}
