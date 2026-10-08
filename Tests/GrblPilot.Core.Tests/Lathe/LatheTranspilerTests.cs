/*
 * LatheTranspilerTests.cs - part of ioSender test library
 *
 * The console's transpiler: the steps an operator pressed, turned into one GCode program.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Text.RegularExpressions;
using GrblPilot.Core.Lathe;

namespace GrblPilot.Core.Tests.Lathe;

/// <summary>
/// A sequence is one program, not a stack of them: the frame is stated once, each cut contributes its
/// motion, the spindle is started only when it changes, and a step that cannot be cut stops the whole
/// program rather than half-writing it.
/// </summary>
public class LatheTranspilerTests
{
    private readonly LatheTranspiler _transpiler = new(new LatheProgramGenerator());

    /// <summary>An empty sequence makes no program at all: nothing to run, nothing to load.</summary>
    [Fact]
    public void AnEmptySequence_MakesNoProgram()
    {
        LatheProgram program = _transpiler.Transpile(LatheSequence.Empty);

        program.IsValid.Should().BeTrue();
        program.Lines.Should().BeEmpty();
        program.Passes.Should().Be(0);
    }

    /// <summary>
    /// A move followed by a cut is one program: the frame opens it (units, plane, diameter mode), the
    /// move is written as the operator asked, the cut reuses the wizard's own CAM, and the program
    /// parks and ends the way a single cut does.
    /// </summary>
    [Fact]
    public void ASequence_StatesTheFrameOnceAndAppendsEachStepsMotion()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters { StockDiameter = 40, FeedRate = 200, SpindleRpm = 800 },
            Steps =
            [
                LatheStep.Rapid(44, 2),
                LatheStep.Facing(1),
            ],
        };

        LatheProgram program = _transpiler.Transpile(sequence);

        program.IsValid.Should().BeTrue();

        // The program opens with the same comment block the script does, line for line, so the two
        // views start on the same line.
        program.Lines[0].Should().Be("(Lathe sequence - GrblPilot, 2 steps)");
        program.Lines[1].Should().Be("(X is a diameter G7; Z0 is the right-hand end of the stock; mm)");
        program.Lines[2].Should().Be("('#' starts a comment in the script)");
        program.Lines[3].Should().Be("G21", "millimetres: the console's numbers are mm");
        program.Lines[4].Should().Be("G90");
        program.Lines[5].Should().Be("G18");
        program.Lines[6].Should().Be("G7");
        program.Lines.Should().ContainInOrder("G0 X44 Z2", "M3 S800", "G1 X0 F200");
        program.Lines[^1].Should().Be("M30");
        program.Lines[^2].Should().Be("M5", "the program stops the spindle it started");

        // Every step reports the program lines it wrote, so the console can put its script beside the
        // program and line the two up.
        program.StepSpans.Should().HaveCount(2, "one span per step");
        program.StepSpans[0].Count.Should().Be(1, "a rapid is one line");
        program.StepSpans[1].Count.Should().BeGreaterThan(1, "a facing pass is several");
    }

    /// <summary>
    /// The spindle is written only when it changes: a run of cuts at one speed is one block, which is
    /// how a sequence reads like an operator's plan rather than a wall of M3.
    /// </summary>
    [Fact]
    public void TheSpindle_IsStartedOnlyWhenItChanges()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters { SpindleRpm = 800 },
            Steps =
            [
                LatheStep.Turning(20, 16, 30),
                LatheStep.Turning(16, 12, 20),
            ],
        };

        LatheProgram program = _transpiler.Transpile(sequence);

        program.Lines.Count(line => line == "M3 S800").Should().Be(1,
            "the spindle is at 800 for the whole sequence, so it is started once");
    }

    /// <summary>
    /// A thread holds one speed whatever the sequence's spindle mode says — the feed is locked to the
    /// spindle, so a speed that followed the diameter would change the pitch as it was being cut.
    /// </summary>
    [Fact]
    public void AThread_HoldsTheSpindleAtOneSpeed()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters
            {
                SpindleMode = SpindleSpeedMode.ConstantSurface, SurfaceSpeed = 120, SpindleRpm = 700,
            },
            Steps = [LatheStep.Threading(20, 1.5, 20, 4)],
        };

        LatheProgram program = _transpiler.Transpile(sequence);

        program.Lines.Should().Contain("M3 S700");
        program.Lines.Should().NotContain(line => line.StartsWith("G96", StringComparison.Ordinal),
            "a surface speed cannot be synchronised to a thread");
        program.Lines.Should().Contain("G76 P1.5 Z-20 I2 J0.46 K0.92", "the canned cycle's block");
    }

    /// <summary>The spindle steps the operator pressed are written as they pressed them.</summary>
    [Fact]
    public void TheSpindleSteps_AreWrittenInOrder()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters { SpindleRpm = 0 },
            Steps =
            [
                LatheStep.SpindleOn(1200, clockwise: false),
                LatheStep.Dwell(0.5),
                LatheStep.SpindleOff(),
            ],
        };

        LatheProgram program = _transpiler.Transpile(sequence);

        program.Lines.Should().ContainInOrder("M4 S1200", "G4 P0.5", "M5");
        program.Lines.Should().NotContain("M3 S0", "no speed setting means no spindle block of its own");
    }

    /// <summary>
    /// A note is written as a comment the controller accepts: brackets inside it are removed, so a
    /// remark with parentheses cannot close the comment early.
    /// </summary>
    [Fact]
    public void AComment_IsWrittenAsASafeComment()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters { SpindleRpm = 0 },
            Steps = [LatheStep.Comment("황삭 (거친) 후 정삭")],
        };

        LatheProgram program = _transpiler.Transpile(sequence);

        program.Lines.Should().Contain("(황삭  거친  후 정삭)");
        program.Lines.Should().NotContain(line => line.Count(c => c == ')') > 1,
            "a bracket inside the note cannot close the comment");
    }

    /// <summary>A move names only the axes it sets: facing changes X without moving along Z.</summary>
    [Fact]
    public void AMove_NamesOnlyTheAxesItSets()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters { SpindleRpm = 0 },
            Steps =
            [
                LatheStep.Rapid(44, null),
                LatheStep.Feed(null, -30),
            ],
        };

        LatheProgram program = _transpiler.Transpile(sequence);

        program.Lines.Should().Contain("G0 X44");
        program.Lines.Should().Contain("G1 Z-30 F200", "a feed move takes the cutting feed");
    }

    /// <summary>
    /// A step that cannot be cut stops the whole program: the console shows the reason instead of
    /// loading a half-written program that would run.
    /// </summary>
    [Fact]
    public void AStepThatCannotBeCut_MakesTheWholeProgramInvalid()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters { StockDiameter = 40, ToolWidth = 3 },
            Steps = [LatheStep.Grooving(10, 5, grooveWidth: 2)],
        };

        LatheProgram program = _transpiler.Transpile(sequence);

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(LatheError.ToolDoesNotFit,
            "the tool is wider than the groove, and that is what the console must say");
        program.Lines.Should().BeEmpty();
    }

    /// <summary>
    /// The steps' own sizes are laid over the settings every step shares, so one feed setting reaches
    /// every cut in the sequence.
    /// </summary>
    [Fact]
    public void ASettingsFeed_ReachesEveryCutInTheSequence()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters { FeedRate = 350, PlungeFeedRate = 60, StepDown = 5 },
            Steps =
            [
                LatheStep.Turning(20, 10, 20),
                LatheStep.Grooving(6, 5, 3),
            ],
        };

        LatheProgram program = _transpiler.Transpile(sequence);

        program.Lines.Should().Contain("G1 X30 Z-20 F350", "turning uses the shared cutting feed");
        program.Lines.Should().Contain("G1 X6 F60", "grooving uses the shared plunge feed");
    }

    /// <summary>The program is written with a dot whatever the operator's culture writes numbers with.</summary>
    [Fact]
    public void TheProgram_IsWrittenInvariantly()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            LatheSequence sequence = new()
            {
                Settings = new LatheParameters { StockDiameter = 40.5, SpindleRpm = 0 },
                Steps = [LatheStep.Rapid(40.5, -1.5)],
            };

            LatheProgram program = _transpiler.Transpile(sequence);

            program.Lines.Should().Contain("G0 X40.5 Z-1.5");
            program.Lines.Should().NotContain(line => Regex.IsMatch(line, @"\d,\d"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
