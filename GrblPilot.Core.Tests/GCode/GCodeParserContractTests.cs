using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Tests.GCode;

/// <summary>
/// Contract tests for <see cref="GCodeParser"/>: a block must yield the command that
/// was actually written, as the concrete token type its consumers expect.
///
/// The parser used to derive motion/modal tokens from <c>GCodeModalState</c> while
/// only updating that state from the tokens it had just produced - a circular
/// dependency that pinned the modal state to its defaults. Every block therefore
/// emitted a fixed representative command (G1/G2/G81 -> G0, G91 -> G90, G20 -> G21,
/// G55 -> G54) as a base <see cref="GCodeToken"/>, and the toolpath emulator produced
/// no movements at all.
/// </summary>
public class GCodeParserContractTests
{
    private static GCodeParser CreateParser()
    {
        var machine = Substitute.For<IMachine>();
        return new GCodeParser(new NGCExpr(machine));
    }

    [Fact]
    public void G1_ProducesG1MotionToken()
    {
        var result = CreateParser().ParseBlock("G1 X5 Y5 F100");

        result.Tokens.Should().Contain(t => t.Command == Commands.G1);
    }

    [Fact]
    public void G1_ProducesLinearMotionTokenType()
    {
        var result = CreateParser().ParseBlock("G1 X5 Y5 F100");

        result.Tokens.Should().Contain(t => t is GCLinearMotion);
    }

    [Fact]
    public void G2_ProducesArcTokenOfArcType()
    {
        var result = CreateParser().ParseBlock("G2 X10 Y10 I5 J0 F100");

        result.Tokens.Should().Contain(t => t.Command == Commands.G2);
        result.Tokens.Should().Contain(t => t is GCArc);
    }

    [Fact]
    public void G91_ProducesG91AndSetsIncrementalMode()
    {
        var parser = CreateParser();
        var result = parser.ParseBlock("G91");

        result.Tokens.Should().Contain(t => t.Command == Commands.G91);
        parser.ModalState.DistanceMode.Should().Be(DistanceMode.Incremental);
    }

    [Fact]
    public void G20_SelectsImperialUnits()
    {
        var result = CreateParser().ParseBlock("G20");

        result.Tokens.Should().Contain(t => t.Command == Commands.G20);
    }

    [Fact]
    public void G55_SelectsCoordinateSystem5()
    {
        var result = CreateParser().ParseBlock("G55");

        result.Tokens.Should().Contain(t => t.Command == Commands.G55);
    }

    [Fact]
    public void G18_SelectsXZPlane()
    {
        var parser = CreateParser();
        parser.ParseBlock("G18");

        parser.ModalState.Plane.Should().Be(Plane.XZ);
    }

    [Fact]
    public void G81_ProducesCannedCycleTokenOfCannedCycleType()
    {
        var result = CreateParser().ParseBlock("G81 X0 Y0 Z-5 R1 F100");

        result.Tokens.Should().Contain(t => t.Command == Commands.G81);
        result.Tokens.Should().Contain(t => t is GCCannedDrill);
    }

    [Fact]
    public void MotionMode_IsRememberedForFollowingAxisOnlyBlock()
    {
        var parser = CreateParser();
        parser.ParseBlock("G1 X5");
        var result = parser.ParseBlock("Y10");

        result.Tokens.Should().Contain(t => t.Command == Commands.G1);
    }

    [Fact]
    public void Emulator_ForG1Move_YieldsOneRunAction()
    {
        var parser = CreateParser();
        var tokens = new List<GCodeToken>();
        tokens.AddRange(parser.ParseBlock("G1 X10 Y20 F100").Tokens);

        var emulator = new GCodeEmulator();
        emulator.SetStartPosition(new Point3D(0, 0, 0));

        emulator.Execute(tokens).Should().NotBeEmpty();
    }

    [Fact]
    public void Emulator_G1Move_EndsAtRequestedCoordinates()
    {
        var parser = CreateParser();
        var tokens = new List<GCodeToken>();
        tokens.AddRange(parser.ParseBlock("G1 X10 Y20 F100").Tokens);

        var emulator = new GCodeEmulator();
        emulator.SetStartPosition(new Point3D(0, 0, 0));

        var move = emulator.Execute(tokens).Last();

        move.End.X.Should().Be(10.0);
        move.End.Y.Should().Be(20.0);
    }
}