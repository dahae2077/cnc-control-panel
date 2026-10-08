using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;

namespace GrblPilot.Core.Tests.Job;

/// <summary>
/// Pins the program time model: what a line is worth, which line it is charged to, and what the model
/// deliberately leaves out. The estimator walks the same parser and emulator the viewer draws with, so
/// these tests are about the units and the wiring rather than about the emulator's own geometry.
/// </summary>
public class ProgramTimeEstimatorTests
{
    /// <summary>An estimator wired like the DI registration: a fresh parser and emulator per estimate.</summary>
    private static ProgramTimeEstimator Estimator(double rapidRate = ProgramTimeEstimator.DefaultRapidRate) =>
        new(new GCodeProgramCompiler(() => new GCodeParser(new NGCExpr(Substitute.For<IMachine>()))),
            () => new GCodeEmulator(),
            rapidRate);

    /// <summary>
    /// A cutting move takes distance ÷ feed. Sixty millimetres at 60 mm/min is one minute — the number the
    /// whole feature rests on, and the one the operator compares the read-out against.
    /// </summary>
    [Fact]
    public void Estimate_FeedMove_TakesDistanceOverFeed()
    {
        JobTimeEstimate estimate = Estimator().Estimate(["G21", "G1 X60 F60"]);

        estimate.TotalSeconds.Should().BeApproximately(60d, 1e-6);
        estimate.SecondsBefore(1).Should().Be(0d);
        estimate.SecondsBefore(2).Should().BeApproximately(60d, 1e-6);
    }

    /// <summary>
    /// An inch program is timed in millimetres: 1 inch at 1 inch/min is 25.4 mm at 25.4 mm/min, still one
    /// minute. This is what pins <c>RunAction.Feed</c> as millimetres per minute — the parser converts the
    /// F word and the positions are converted here, and mixing the two up would put the estimate off by
    /// 25.4×
    /// </summary>
    [Fact]
    public void Estimate_InchProgram_TimesInMillimetresPerMinute()
    {
        JobTimeEstimate estimate = Estimator().Estimate(["G20", "G1 X1 F1"]);

        estimate.TotalSeconds.Should().BeApproximately(60d, 1e-6);
    }

    /// <summary>A rapid is timed at the rapid rate, not at the feed rate that happens to be modal.</summary>
    [Fact]
    public void Estimate_Rapid_UsesTheRapidRate()
    {
        JobTimeEstimate estimate = Estimator(rapidRate: 3000d).Estimate(["G21", "F600", "G0 X100"]);

        estimate.TotalSeconds.Should().BeApproximately(2d, 1e-6);
    }

    /// <summary>
    /// A move is charged to the line that asked for it, not to the line before it: the time of a move is
    /// what makes a progress percentage weighted, and a line number that skips comments used to be the
    /// kind of thing that silently shifted every estimate by the header of the file.
    /// </summary>
    [Fact]
    public void Estimate_ChargesEachMoveToItsOwnLine()
    {
        JobTimeEstimate estimate = Estimator().Estimate(
            ["(header comment)", "; another comment", "", "G21", "G1 X30 F60", "G1 X60 F60", "M2"]);

        estimate.LineCount.Should().Be(7);
        estimate.SecondsBefore(4).Should().Be(0d);
        estimate.SecondsBefore(5).Should().BeApproximately(30d, 1e-6, "the first move is the fifth line");
        estimate.SecondsBefore(6).Should().BeApproximately(60d, 1e-6);
        estimate.TotalSeconds.Should().BeApproximately(60d, 1e-6);
    }

    /// <summary>
    /// An arc is timed by the path it cuts, not by the straight line between its ends: a quarter circle of
    /// R10 is 15.7 mm of travel, so at 100 mm/min it is not the 6 mm of a chord's worth of time.
    /// </summary>
    [Fact]
    public void Estimate_Arc_TimesThePathNotTheChord()
    {
        double quarterCircle = Math.PI * 10d / 2d;   // ≈ 15.708 mm

        // G3 and not G2: clockwise from (10, 0) around the origin to (0, 10) is the long way round, which
        // is what the arc direction means — 47 mm of travel rather than 15.7.
        JobTimeEstimate estimate = Estimator().Estimate(["G21", "G0 X10 Y0", "G1 F100", "G3 X0 Y10 I-10 J0"]);

        estimate.SecondsBefore(3).Should().BeApproximately(0.2d, 1e-6, "the rapid to the start of the arc");
        estimate.SecondsBefore(4).Should().BeApproximately(0.2d + (quarterCircle / 100d * 60d), 0.2d,
            "the arc is charged to its own line, at the length of the path it cuts");
    }

    /// <summary>
    /// A canned cycle's rapid and feed moves are its own — the emulator builds them — and they still belong
    /// to the block that asked for the cycle, so the drilling of one hole is charged to one line.
    /// </summary>
    [Fact]
    public void Estimate_CannedCycle_ChargesTheBlockThatAskedForIt()
    {
        JobTimeEstimate estimate = Estimator().Estimate(["G21", "G0 X0 Y0", "G1 Z5 F100", "G81 Z-5 R1 F50", "G80"]);

        double approach = estimate.SecondsBefore(3);   // lines 0-2: the G21, the empty rapid, the 5 mm down
        double throughTheCycle = estimate.SecondsBefore(4);

        approach.Should().BeApproximately(3d, 1e-6, "5 mm of approach at 100 mm/min");
        throughTheCycle.Should().BeGreaterThan(approach, "the cycle's moves belong to the G81 line");
        estimate.TotalSeconds.Should().Be(throughTheCycle, "G80 moves nothing of its own");
    }

    /// <summary>
    /// What the model leaves out is pinned here so nobody reads the number as a promise: a dwell and a tool
    /// change cost real time and are not in the estimate. The live prediction is what corrects for those,
    /// by measuring the run (see <see cref="JobEta"/>).
    /// </summary>
    [Fact]
    public void Estimate_IgnoresDwellsAndToolChanges()
    {
        JobTimeEstimate estimate = Estimator().Estimate(["G21", "G4 P30", "T1 M6", "G1 X60 F60"]);

        estimate.TotalSeconds.Should().BeApproximately(60d, 1e-6, "only the move is timed");
    }

    /// <summary>A program with nothing to time still answers, with no lines and no seconds.</summary>
    [Fact]
    public void Estimate_EmptyProgram_IsEmpty()
    {
        JobTimeEstimate estimate = Estimator().Estimate([]);

        estimate.LineCount.Should().Be(0);
        estimate.TotalSeconds.Should().Be(0d);
    }

    /// <summary>A comment-only program is all zero, whatever it says.</summary>
    [Fact]
    public void Estimate_CommentOnlyProgram_HasNoWork()
    {
        JobTimeEstimate estimate = Estimator().Estimate(["(nothing to do)", "; indeed"]);

        estimate.LineCount.Should().Be(2);
        estimate.TotalSeconds.Should().Be(0d);
    }
}
