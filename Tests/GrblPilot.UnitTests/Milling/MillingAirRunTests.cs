/*
 * MillingAirRunTests.cs - part of ioSender test library
 *
 * The traced program: the job's own paths, lifted clear of the stock, with the spindle left alone.
 */

using FluentAssertions;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

public class MillingAirRunTests
{
    private readonly MillingProgramGenerator _generator = new();

    /// <summary>A facing pass over a 100 × 50 block, two millimetres deep.</summary>
    private static MillingJob FaceJob() => new()
    {
        Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
        Operations =
        [
            new MillingOperationSpec
            {
                Operation = MillingOperation.Face,
                Tool = new MillingTool { Kind = MillingToolKind.EndMill, Diameter = 6 },
                Parameters = new MillingParameters
                {
                    Width = 100,
                    Height = 50,
                    Depth = 2,
                    ToolDiameter = 6,
                    StepDown = 1,
                    StepOverPercent = 50,
                    FeedRate = 300,
                    PlungeFeedRate = 100,
                },
            },
        ],
    };

    [Fact]
    public void TheAirRun_KeepsTheJobsPaths_AndLiftsEveryLevelAboveTheStock()
    {
        MillingProgram cut = _generator.Generate(FaceJob());
        MillingProgram traced = MillingAirRun.Program(FaceJob(), _generator);

        traced.IsValid.Should().BeTrue();
        traced.Lines.Should().HaveCount(cut.Lines.Count, "the air run is the same program, line for line");

        cut.Lines.Should().Contain(line => line.StartsWith("G1 Z-1", StringComparison.Ordinal));
        traced.Lines.Should().Contain(line => line.StartsWith("G1 Z11", StringComparison.Ordinal),
            "one millimetre below the top, lifted ten clear of it");

        cut.Lines.Should().Contain(line => line.StartsWith("G1 Z-2", StringComparison.Ordinal));
        traced.Lines.Should().Contain(line => line.StartsWith("G1 Z10", StringComparison.Ordinal),
            "the deepest pass runs exactly ten millimetres above the top");

        traced.Lines.Where(line => line.StartsWith("G0 X", StringComparison.Ordinal))
            .Should().Equal(cut.Lines.Where(line => line.StartsWith("G0 X", StringComparison.Ordinal)),
                "the plan is untouched — only the height changes");
    }

    [Fact]
    public void TheAirRun_NeverTurnsTheSpindleOn()
    {
        MillingJob job = FaceJob() with { SpindleControl = MillingSpindleControl.Program };
        job = job.Add(job.Operations[0] with
        {
            Parameters = job.Operations[0].Parameters with { SpindleRpm = 8000 },
        });

        MillingProgram cut = _generator.Generate(job);
        cut.Lines.Should().Contain(line => line == "M3" || line.StartsWith("M3 ", StringComparison.Ordinal),
            "a program-controlled spindle is started by the cut");

        MillingProgram traced = MillingAirRun.Program(job, _generator);

        traced.Lines.Should().NotContain(line => line == "M3" || line.StartsWith("M3 ", StringComparison.Ordinal),
            "the traced program must not start the cutter");
        traced.Lines.Should().NotContain(line => line == "M5", "…nor stop it");
    }

    [Fact]
    public void AnAirRunOfAJobThatCannotBeCut_IsRefusedWithTheGeneratorsReason()
    {
        MillingProgram traced = MillingAirRun.Program(
            FaceJob() with { Stock = new MillingStock { Width = 0, Height = 50, Thickness = 20 } }, _generator);

        traced.IsValid.Should().BeFalse();
        traced.Lines.Should().BeEmpty();
    }

    [Fact]
    public void ACommentKeepsItsText_AndTheArcOffsetsAreNotMistakenForHeights()
    {
        MillingProgram traced = MillingAirRun.Lift(
            MillingProgram.Valid(
                ["(Milling wizard: round pocket 20, tool 6, depth 2)", "G2 X3 Y0 Z-2 I-3 J0 F100"], 1, 2),
            10);

        traced.Lines[0].Should().Be("(Milling wizard: round pocket 20, tool 6, depth 2)");
        traced.Lines[1].Should().Be("G2 X3 Y0 Z10 I-3 J0 F100",
            "only the Z word is lifted — the arc's I and J are the path");
    }

    [Fact]
    public void AHeightBelowTheStock_IsRefused()
    {
        Action lift = () => MillingAirRun.Program(FaceJob(), _generator, height: -1);

        lift.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void TheBox_IsTheJobsOwnEnvelope_LiftedByItsDepthAndTheClearance()
    {
        MillingEnvelope box = MillingAirRun.Box(FaceJob(), height: 10);

        // A 100 × 50 face with a 6 mm cutter runs its centre 3 mm past every edge; the cut is 2 mm deep.
        box.MinX.Should().BeApproximately(-3, 0.001);
        box.MaxX.Should().BeApproximately(103, 0.001);
        box.MinY.Should().BeApproximately(-3, 0.001);
        box.MaxY.Should().BeApproximately(53, 0.001);
        box.MinZ.Should().BeApproximately(10, 0.001, "the deepest pass is lifted exactly clear of the top");
        box.MaxZ.Should().BeApproximately(17, 0.001, "the 5 mm retract is lifted by the same 12 mm");
    }

    [Fact]
    public void TheAirRun_StaysInsideTheBoxItWasBuiltFrom()
    {
        MillingJob job = FaceJob();

        MillingAirRun.Refusals(MillingAirRun.Program(job, _generator), MillingAirRun.Box(job))
            .Should().BeEmpty("the traced program must pass the pre-flight it was measured by");
    }

    [Theory]
    [InlineData("M3 S8000", "the spindle")]
    [InlineData("M7", "coolant")]
    [InlineData("M6 T1", "a tool change")]
    [InlineData("G53 X0 Y0", "machine coordinates")]
    [InlineData("G91 X1", "an incremental move")]
    [InlineData("G7", "the lathe's diameter frame")]
    [InlineData("G92 X0", "a coordinate offset")]
    [InlineData("A10", "an axis the milling program does not use")]
    [InlineData("X200", "a move outside the cleared box")]
    [InlineData("Z-2", "a move below the cleared box")]
    public void AProgramThatIsNotAnAirRun_IsRefusedBeforeItIsSent(string line, string because)
    {
        MillingJob job = FaceJob();
        MillingProgram program = MillingProgram.Valid([line], passes: 0, depth: 0);

        MillingAirRun.Refusals(program, MillingAirRun.Box(job))
            .Should().ContainSingle(refusal => refusal.Contains("line 1"),
                $"'{line}' is {because} and must be refused");
    }

    [Fact]
    public void TheReturnProgram_PutsTheToolBackOverItsOwnSpot()
    {
        IReadOnlyList<string> lines = MillingAirRun.ReturnProgram(new Point6D { X = 0, Y = 0, Z = 0 });

        lines.Should().Equal("G21", "G90", "G17", "G0 Z0", "G0 X0 Y0", "M30");
    }

    [Fact]
    public void NoReturnProgram_IsBuiltWithoutAFiniteStart()
    {
        MillingAirRun.ReturnProgram(new Point6D { X = double.NaN }).Should().BeEmpty();
    }
}
