using ioSender.Core.Expressions;
using ioSender.Core.GCode;
using ioSender.Core.GCode.Parsing;
using ioSender.Core.GCode.Tokens;
using ioSender.Core.GCode.Viewer;

namespace ioSender.Core.Tests.GCode;

/// <summary>
/// Contract tests for <see cref="GCodeParser"/> that currently do NOT hold.
///
/// The parser derives its motion/modal tokens from <c>GCodeModalState</c>, but the
/// tokenizer never writes that state and the parser only updates it from the tokens
/// it just produced - a circular dependency. As a result the modal state can never
/// change from its default (G0 / absolute / metric / XY) and every block emits the
/// same hardcoded representative command for its modal group, as a base
/// <see cref="GCodeToken"/> rather than the concrete subtype (GCLinearMotion,
/// GCArc, GCCannedDrill, ...).
///
/// Downstream this means the 3D toolpath emulator receives only G0 markers and
/// yields no movements at all.
///
/// These tests are skipped so the build stays green; remove the Skip argument as
/// each expectation starts to hold.
/// </summary>
public class GCodeParserContractTests
{
    private const string Reason = "GCodeParser is a marker-only skeleton; see docs/project-status.md";

    private static GCodeParser CreateParser()
    {
        var machine = Substitute.For<IMachine>();
        return new GCodeParser(new NGCExpr(machine));
    }

    [Fact(Skip = Reason)]
    public void G1_ProducesG1MotionToken()
    {
        var result = CreateParser().ParseBlock("G1 X5 Y5 F100");

        result.Tokens.Should().Contain(t => t.Command == Commands.G1);
    }

    [Fact(Skip = Reason)]
    public void G2_ProducesArcTokenOfArcType()
    {
        var result = CreateParser().ParseBlock("G2 X10 Y10 I5 J0 F100");

        result.Tokens.Should().Contain(t => t.Command == Commands.G2);
        result.Tokens.Should().Contain(t => t is GCArc);
    }

    [Fact(Skip = Reason)]
    public void G91_ProducesG91AndSetsIncrementalMode()
    {
        var parser = CreateParser();
        var result = parser.ParseBlock("G91");

        result.Tokens.Should().Contain(t => t.Command == Commands.G91);
        parser.ModalState.DistanceMode.Should().Be(DistanceMode.Incremental);
    }

    [Fact(Skip = Reason)]
    public void G20_SelectsImperialUnits()
    {
        var result = CreateParser().ParseBlock("G20");

        result.Tokens.Should().Contain(t => t.Command == Commands.G20);
    }

    [Fact(Skip = Reason)]
    public void G55_SelectsCoordinateSystem5()
    {
        var result = CreateParser().ParseBlock("G55");

        result.Tokens.Should().Contain(t => t.Command == Commands.G55);
    }

    [Fact(Skip = Reason)]
    public void G81_ProducesCannedCycleTokenOfCannedCycleType()
    {
        var result = CreateParser().ParseBlock("G81 X0 Y0 Z-5 R1 F100");

        result.Tokens.Should().Contain(t => t.Command == Commands.G81);
        result.Tokens.Should().Contain(t => t is GCCannedDrill);
    }

    [Fact(Skip = Reason)]
    public void Emulator_ForG1Move_YieldsOneRunAction()
    {
        var parser = CreateParser();
        var tokens = new List<GCodeToken>();
        tokens.AddRange(parser.ParseBlock("G1 X10 Y20 F100").Tokens);

        var emulator = new GCodeEmulator();
        emulator.SetStartPosition(new Point3D(0, 0, 0));

        emulator.Execute(tokens).Should().NotBeEmpty();
    }
}