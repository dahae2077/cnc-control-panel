using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode;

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

    [Fact]
    public void G92_ProducesCoordinateOffsetTokenWithItsAxisWords()
    {
        var result = CreateParser().ParseBlock("G92 X0 Y0");

        result.Tokens.Should().Contain(t => t is GCAxisCommand9 && t.Command == Commands.G92);
    }

    [Fact]
    public void G92_DoesNotTurnAxisWordsIntoAMotion()
    {
        // The non-modal group used to be emitted as a fixed G0, so the axis words of the very
        // same block also became a G0 move to those coordinates.
        var result = CreateParser().ParseBlock("G92 X0 Y0");

        result.Tokens.Should().NotContain(t =>
            t.Command == Commands.G0 || t.Command == Commands.G1);
    }

    [Fact]
    public void G92_DoesNotResetTheActiveMotionMode()
    {
        var parser = CreateParser();
        parser.ParseBlock("G1 X5");
        parser.ParseBlock("G92 X0");
        var result = parser.ParseBlock("Y10");

        result.Tokens.Should().Contain(t => t.Command == Commands.G1,
            "the block after G92 continues the cut, it does not become a rapid");
    }

    [Fact]
    public void G4_ProducesADwellToken()
    {
        var result = CreateParser().ParseBlock("G4 P100");

        result.Tokens.Should().Contain(t => t.Command == Commands.G4);
        result.Tokens.Should().NotContain(t => t.Command == Commands.G0);
    }

    [Fact]
    public void G53_KeepsTheMotionWordOfTheSameBlock()
    {
        var result = CreateParser().ParseBlock("G53 G0 X0");

        result.Tokens.Should().Contain(t => t.Command == Commands.G53);
        result.Tokens.Should().Contain(t => t.Command == Commands.G0);
    }

    [Fact]
    public void BlockWithTwoGWords_ProducesBothCommands()
    {
        // Two G words used to be rejected as a repeated word, so blocks like `G90 G0 X10` —
        // which post processors emit all the time — parsed into nothing at all.
        var result = CreateParser().ParseBlock("G90 G0 X10");

        result.Success.Should().BeTrue();
        result.Tokens.Should().Contain(t => t.Command == Commands.G90);
        result.Tokens.Should().Contain(t => t.Command == Commands.G0);
    }

    [Fact]
    public void BlockWithTwoMWords_ProducesBothCommands()
    {
        var result = CreateParser().ParseBlock("M3 M8");

        result.Success.Should().BeTrue();
        result.Tokens.Should().Contain(t => t.Command == Commands.M3);
        result.Tokens.Should().Contain(t => t.Command == Commands.M8);
    }

    [Fact]
    public void TwoCodesFromTheSameModalGroup_AreStillRejected()
    {
        var result = CreateParser().ParseBlock("G0 G1 X10");

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Modal group conflict");
    }

    [Fact]
    public void RepeatedAxisWord_IsStillRejected()
    {
        var result = CreateParser().ParseBlock("G1 X10 X20");

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("Repeated word");
    }

    [Fact]
    public void G68_ProducesARotateTokenCarryingTheAngle()
    {
        // The emulator reads the angle off GCRotate; a plain token meant G68 was ignored.
        var result = CreateParser().ParseBlock("G68 R90");

        GCRotate rotate = result.Tokens.OfType<GCRotate>().Single();
        rotate.Command.Should().Be(Commands.G68);
        rotate.R.Should().Be(90d);
    }

    [Fact]
    public void G51_ProducesAScalingTokenCarryingTheFactors()
    {
        var result = CreateParser().ParseBlock("G51 X2 Y3");

        GCScaling scaling = result.Tokens.OfType<GCScaling>().Single();
        scaling.Command.Should().Be(Commands.G51);
        scaling.X.Should().Be(2d);
        scaling.Y.Should().Be(3d);
    }

    [Fact]
    public void G431_ProducesAToolOffsetTokenCarryingTheAxisWords()
    {
        var result = CreateParser().ParseBlock("G43.1 Z-1.5");

        GCToolOffsets toolOffset = result.Tokens.OfType<GCToolOffsets>().Single();
        toolOffset.Command.Should().Be(Commands.G43_1);
        toolOffset.Z.Should().Be(-1.5d);
    }

    [Fact]
    public void G43_ProducesAToolOffsetTokenCarryingItsHWord()
    {
        // The H word names the tool whose length offset applies; a plain token dropped it, so the
        // emulator had nothing to look the offset up by.
        var result = CreateParser().ParseBlock("G43 H3 Z5");

        GCToolOffsets toolOffset = result.Tokens.OfType<GCToolOffsets>().Single();
        toolOffset.Command.Should().Be(Commands.G43);
        toolOffset.H.Should().Be(3);
    }

    [Fact]
    public void G4_WithoutADwellTime_IsRejected()
    {
        // The parser ran no semantic check at all before, so a block missing the word its command
        // requires parsed as though it were complete.
        var result = CreateParser().ParseBlock("G4");

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("P");
    }

    [Fact]
    public void Arc_WithoutRorIJK_IsRejected()
    {
        var result = CreateParser().ParseBlock("G2 X10 Y10");

        result.Success.Should().BeFalse();
        result.ErrorMessage.Should().Contain("R");
    }

    [Fact]
    public void Arc_WithIJK_IsAccepted()
    {
        CreateParser().ParseBlock("G2 X10 Y10 I5 J0").Success.Should().BeTrue();
    }

    [Fact]
    public void ContinuedMotion_WithoutAGWord_IsNotValidated()
    {
        // A block that only continues the active motion mode carries no command of its own, so
        // there is nothing to require words for.
        var parser = CreateParser();
        parser.ParseBlock("G1 X5");

        parser.ParseBlock("Y10").Success.Should().BeTrue();
    }

    [Fact]
    public void RejectedBlock_DoesNotChangeTheModalState()
    {
        // A block that fails validation must not half-apply itself.
        var parser = CreateParser();

        parser.ParseBlock("G4").Success.Should().BeFalse();
        parser.ModalState.FeedRateMode.Should().Be(FeedRateMode.UnitsPerMin);
    }
}