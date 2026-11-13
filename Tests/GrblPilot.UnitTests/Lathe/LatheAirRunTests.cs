/*
 * LatheAirRunTests.cs - part of ioSender test library
 *
 * The pre-flight an air run gets before a single line is sent: no spindle, no coolant, no other
 * axis, every motion inside the box the operator cleared — and a return program that comes back in
 * the units the start position was read in.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Lathe;

namespace GrblPilot.UnitTests.Lathe;

/// <summary>
/// The air run is the console's own program with the spindle left alone. These tests pin the
/// pre-flight, because the program is the one thing that decides whether a mill moves in the air or
/// into something: the checks have to catch a spindle start, a foreign axis and a move outside the
/// box before the job runner sees the lines.
/// </summary>
public class LatheAirRunTests
{
    private static readonly LatheParameters AirSettings = new()
    {
        StockDiameter = 20,
        StockLength = 30,
        StartDiameter = 20,
        EndDiameter = 18,
        Length = 8,
        Depth = 1,
        StepDown = 1,
        FeedRate = 300,
        PlungeFeedRate = 150,
        Clearance = 2,
        SpindleRpm = 0,
    };

    /// <summary>The face-and-turn program the console makes, with the spindle left alone.</summary>
    private static LatheProgram FaceAndTurn() =>
        new LatheTranspiler(new LatheProgramGenerator()).Transpile(new LatheSequence
        {
            Settings = AirSettings,
            Steps = [LatheStep.Facing(1), LatheStep.Turning(20, 18, 8)],
        });

    /// <summary>The console's own face-and-turn program passes the pre-flight untouched.</summary>
    [Fact]
    public void TheConsoleFaceAndTurnProgram_IsAnAirRun()
    {
        LatheProgram program = FaceAndTurn();

        program.IsValid.Should().BeTrue();
        program.Lines.Should().Contain("G7");

        LatheAirRun.Refusals(program, LatheAirRunEnvelope.Standard).Should().BeEmpty(
            "a turner's face and outside diameter over 20 mm is inside the default box");
    }

    /// <summary>
    /// A spindle speed of zero is what leaves M3/M5 out of the program — the air run has no tool and
    /// must not ask the controller to spin anything.
    /// </summary>
    [Fact]
    public void AProgramWithASpindle_IsRefused()
    {
        LatheProgram program = new LatheTranspiler(new LatheProgramGenerator()).Transpile(
            new LatheSequence
            {
                Settings = AirSettings with { SpindleRpm = 800 },
                Steps = [LatheStep.Facing(1)],
            });

        program.Lines.Should().Contain("M3 S800");

        IReadOnlyList<string> refusals = LatheAirRun.Refusals(program, LatheAirRunEnvelope.Standard);

        refusals.Should().ContainMatch("*M3*spindle*");
    }

    /// <summary>A word for an axis the lathe does not use is a move the operator never asked for.</summary>
    [Fact]
    public void AProgramWithAnotherAxis_IsRefused()
    {
        LatheProgram program = new() { Lines = ["G21", "G90", "G0 X5 Y5", "M30"] };

        LatheAirRun.Refusals(program, LatheAirRunEnvelope.Standard).Should()
            .ContainMatch("*Y*moves an axis*");
    }

    /// <summary>Machine coordinates and homing move outside the box the operator cleared.</summary>
    [Theory]
    [InlineData("G0 X10 Z0", "G53 G0 X10 Z0")]
    [InlineData("G0 X10 Z0", "G28 G91 Z0")]
    public void AProgramThatLeavesTheWorkEnvelope_IsRefused(string allowed, string refused)
    {
        LatheAirRun.Refusals(new LatheProgram { Lines = [allowed] }, LatheAirRunEnvelope.Standard)
            .Should().BeEmpty();
        LatheAirRun.Refusals(new LatheProgram { Lines = [refused] }, LatheAirRunEnvelope.Standard)
            .Should().NotBeEmpty();
    }

    /// <summary>A move outside the cleared box is refused with the number that left it.</summary>
    [Fact]
    public void AMotionOutsideTheBox_NamesTheWordThatLeftIt()
    {
        LatheProgram program = new() { Lines = ["G0 X100 Z0"] };

        LatheAirRun.Refusals(program, LatheAirRunEnvelope.Standard).Should()
            .ContainMatch("*X100*leaves the cleared box*");
    }

    /// <summary>
    /// The return comes back in radius mode: the start position was read while G8 was active, so a
    /// G7 return would halve every X and stop the tool short of where it began.
    /// </summary>
    [Fact]
    public void TheReturnProgram_GoesBackInRadiusMode()
    {
        IReadOnlyList<string> lines = LatheAirRun.ReturnProgram(new Point6D { X = 12.5, Y = 1, Z = -3 });

        lines.Should().ContainInOrder("G90", "G8", "G0 X12.5 Z-3", "M30");
        lines.Should().NotContain(line => line.StartsWith("G7"), "a diameter return would halve X");
    }

    /// <summary>A start position the controller did not report is not something to move to.</summary>
    [Fact]
    public void AnUnknownStartPosition_MakesNoReturnProgram()
    {
        LatheAirRun.ReturnProgram(new Point6D { X = double.NaN, Z = 0 }).Should().BeEmpty();
    }
}
