/*
 * LatheProgramGeneratorTests.cs - part of ioSender test library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Text.RegularExpressions;
using GrblPilot.Core.Lathe;

namespace GrblPilot.Core.Tests.Lathe;

/// <summary>
/// The lathe wizard's CAM: the program each operation produces, and what it refuses to produce.
/// </summary>
/// <remarks>
/// The assertions are about the shape of the path — what the tool's X is allowed to be, which way it
/// leaves a cut, how deep the last pass goes — because those are the things that decide whether a
/// program cuts the part or the chuck. Nothing here needs a controller or a UI.
/// </remarks>
public class LatheProgramGeneratorTests
{
    private readonly LatheProgramGenerator _generator = new();

    // ── Facing ──────────────────────────────────────────

    /// <summary>
    /// Facing takes the whole end face: the tool cross-feeds from outside the stock to the centre
    /// (X0, the spindle axis) at each depth level, which is what takes the pip out of the middle.
    /// </summary>
    [Fact]
    public void Facing_CrossFeedsToTheCentreAtEachDepthLevel()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Facing,
            new LatheParameters { StockDiameter = 40, Depth = 2, StepDown = 1 });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(2, "1 and 2mm off the end");
        program.FinalDiameter.Should().Be(0, "a faced end is measured along Z, not across");

        program.Lines[0].Should().Be("(Lathe wizard: face Ø40 to depth 2)");
        program.Lines.Should().Contain("G0 Z-1").And.Contain("G0 Z-2");
        program.Lines.Should().Contain("G1 X0 F200", "the face is taken to the centre");
        program.Lines.Should().Contain("G0 X44", "a Ø40 stock clears by the clearance on both sides");
    }

    [Theory]
    [InlineData(0, 2, 1)]
    [InlineData(40, 0, 1)]
    [InlineData(40, 2, 0)]
    public void Facing_RefusesDimensionsThatCannotBeCut(double stock, double depth, double stepDown)
    {
        LatheProgram program = _generator.Generate(LatheOperation.Facing,
            new LatheParameters { StockDiameter = stock, Depth = depth, StepDown = stepDown });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(LatheError.InvalidDimensions);
        program.Lines.Should().BeEmpty("nothing is cut when the parameters cannot be cut");
    }

    // ── Turning ─────────────────────────────────────────

    /// <summary>
    /// Turning brings the outside down to size a step-down at a time — a whole step off the radius
    /// means two off the diameter — and the last pass is the finished size, not the last whole
    /// multiple of the step.
    /// </summary>
    [Fact]
    public void Turning_TakesEqualPassesDownToTheFinishedDiameter()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Turning,
            new LatheParameters
            {
                StockDiameter = 40, StartDiameter = 20, EndDiameter = 20, Length = 30, StepDown = 2,
            });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(5, "Ø40 to Ø20 is 10mm of radius at 2mm a pass");
        program.FinalDiameter.Should().Be(20);

        program.Lines.Should().Contain("G1 X36 Z-30 F200", "the first roughing pass");
        program.Lines.Should().Contain("G1 X20 Z-30 F200", "and the finishing pass on the size");
        program.Lines.Should().Contain("G1 X44 F200",
            "every pass leaves the cut outward at the feed, which is what forms the shoulder");

        CutX(program).Should().OnlyContain(x => x >= 20 - 1e-9,
            "no pass may cut inside the finished diameter");
    }

    /// <summary>
    /// A taper is the same motion with the X word moving during the feed, and the approach sits on
    /// the finished line extended — where a hand-ground cone would start it, not one shifted by the
    /// clearance, which would cut the cone at the wrong angle.
    /// </summary>
    [Fact]
    public void Turning_CutsATaperOnTheLineTheOperatorAsked()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Turning,
            new LatheParameters
            {
                StockDiameter = 40, StartDiameter = 20, EndDiameter = 30, Length = 20,
                StepDown = 1, Clearance = 1,
            });

        program.IsValid.Should().BeTrue();
        program.Lines.Should().Contain("G1 X30 Z-20 F200", "the finishing pass ends on the far size");
        program.Lines.Should().Contain("G0 X19.5 Z1",
            "the approach is on the taper's own line — Ø20 at Z0 means Ø19.5 at the clearance");
    }

    [Fact]
    public void Turning_RefusesAFinishedSizeThatLeavesNothingToCut()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Turning,
            new LatheParameters { StockDiameter = 20, StartDiameter = 20, EndDiameter = 20 });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(LatheError.NoMaterialToRemove);
        program.Lines.Should().BeEmpty();
    }

    // ── Profiling ───────────────────────────────────────

    /// <summary>
    /// Profiling turns a diameter for a length and faces the shoulder left standing at the far end,
    /// which is the step a bearing or a collet sits against.
    /// </summary>
    [Fact]
    public void Profiling_TurnsTheStepAndFacesTheShoulder()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Profiling,
            new LatheParameters { StockDiameter = 40, EndDiameter = 20, Length = 30, StepDown = 5 });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(2);
        program.FinalDiameter.Should().Be(20);

        program.Lines.Should().Contain("G0 X30 Z2", "the roughing step, one step-down off the size");
        program.Lines.Should().Contain("G0 X20 Z2", "and the finishing step");
        program.Lines.Should().Contain("G1 Z-30 F200");
        program.Lines.Should().Contain("G1 X40 F200", "each pass faces the shoulder out to the stock");
    }

    [Fact]
    public void Profiling_RefusesAStepThatLeavesNoMaterial()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Profiling,
            new LatheParameters { StockDiameter = 20, EndDiameter = 20 });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(LatheError.NoMaterialToRemove);
    }

    // ── Grooving ────────────────────────────────────────

    /// <summary>
    /// A groove wider than the tool is cut by as many plunges as it takes, stepped along by the
    /// tool's own width with the last one flush with the far wall — which is what keeps the groove
    /// the width the operator asked for.
    /// </summary>
    [Fact]
    public void Grooving_StepsTheToolAlongTheGrooveByItsOwnWidth()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Grooving,
            new LatheParameters
            {
                StockDiameter = 40, TargetDiameter = 10, Length = 5, GrooveWidth = 6, ToolWidth = 3,
            });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(2, "6mm of groove at 3mm a plunge");
        program.FinalDiameter.Should().Be(10);

        // The groove runs 5mm to 11mm from the end; a 3mm tool sits at 6.5 and again at 9.5.
        program.Lines.Should().Contain("G0 Z-6.5").And.Contain("G0 Z-9.5");
        program.Lines.Should().Contain("G1 X10 F50", "the plunge goes in at the plunge feed");
        program.Lines.Should().Contain("G0 X44", "and comes back out clear of the work");
    }

    /// <summary>A groove one tool width wide is a single plunge.</summary>
    [Fact]
    public void Grooving_OneToolWidthOfGrooveIsOnePlunge()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Grooving,
            new LatheParameters
            {
                StockDiameter = 40, TargetDiameter = 10, Length = 5, GrooveWidth = 3, ToolWidth = 3,
            });

        program.Passes.Should().Be(1);
        program.Lines.Should().Contain("G0 Z-6.5").And.NotContain("G0 Z-9.5");
    }

    /// <summary>
    /// A groove narrower than the tool cannot be cut to size — the tool would take the walls with it.
    /// </summary>
    [Fact]
    public void Grooving_RefusesAGrooveNarrowerThanTheTool()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Grooving,
            new LatheParameters
            {
                StockDiameter = 40, TargetDiameter = 10, Length = 5, GrooveWidth = 2, ToolWidth = 3,
            });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(LatheError.ToolDoesNotFit);
        program.Lines.Should().BeEmpty();
    }

    [Fact]
    public void Grooving_RefusesACoreAtTheStockDiameter()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Grooving,
            new LatheParameters
            {
                StockDiameter = 40, TargetDiameter = 40, Length = 5, GrooveWidth = 3, ToolWidth = 3,
            });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(LatheError.NoMaterialToRemove);
    }

    /// <summary>
    /// Parting off is the same cut taken to the centre: the operator sets the core to zero and the
    /// program plunges to the axis.
    /// </summary>
    [Fact]
    public void Grooving_TakenToTheCentreIsAPartingCut()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Grooving,
            new LatheParameters
            {
                StockDiameter = 40, TargetDiameter = 0, Length = 25, GrooveWidth = 3, ToolWidth = 3,
            });

        program.IsValid.Should().BeTrue("a core of zero is a parting cut, not an invalid size");
        program.Lines.Should().Contain("G1 X0 F50", "the tool goes all the way to the axis");
    }

    // ── Boring ──────────────────────────────────────────

    /// <summary>
    /// Boring opens the hole a step-down at a time and leaves along the hole — inward in X — rather
    /// than back across the wall it has just cut, which is what a boring bar has to do.
    /// </summary>
    [Fact]
    public void Boring_OpensTheBoreAndLeavesAlongIt()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Boring,
            new LatheParameters
            {
                StartDiameter = 10, TargetDiameter = 20, Length = 30, StepDown = 2,
            });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(3, "Ø10 to Ø20 is 5mm of radius at 2mm a pass");
        program.FinalDiameter.Should().Be(20);

        program.Lines.Should().Contain("G0 X14 Z2", "the first pass");
        program.Lines.Should().Contain("G0 X20 Z2", "and the finishing pass, on the size");
        program.Lines.Should().Contain("G0 X6", "the bar comes out inside the hole it is opening");
        program.Lines.Should().Contain("G1 Z-30 F200");
    }

    [Fact]
    public void Boring_RefusesABoreNoBiggerThanTheHole()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Boring,
            new LatheParameters { StartDiameter = 20, TargetDiameter = 10 });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(LatheError.NoMaterialToRemove);
    }

    // ── Threading ───────────────────────────────────────

    /// <summary>
    /// G33 threading is one synchronised pass per block, from the first cut to the full depth. The
    /// passes keep the area each one cuts about equal (the square-root schedule), so the first pass
    /// is not the one that takes the deepest cut.
    /// </summary>
    [Fact]
    public void Threading_StepsInOnTheSquareRootSchedule()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Threading,
            new LatheParameters
            {
                TargetDiameter = 20, Pitch = 1.5, Length = 20, ThreadPasses = 4,
                ThreadMethod = ThreadMethod.RepeatedPasses,
            });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(4);
        program.FinalDiameter.Should().Be(20);

        program.Lines.Count(line => line.StartsWith("G33 ", StringComparison.Ordinal))
            .Should().Be(4, "one synchronised pass per block");

        // Every pass is the pitch over the same length; only the infeed differs.
        program.Lines.Should().OnlyContain(line => !line.StartsWith("G33 ", StringComparison.Ordinal)
                                                   || line == "G33 Z-20 K1.5");

        // 0.6134·P is 0.9201mm of depth; the first pass cuts √(1/4) of it, Ø19.08.
        program.Lines.Should().Contain("G0 X19.08");
        program.Lines.Should().Contain("G0 X18.16");
    }

    /// <summary>
    /// G76 hands the whole thread to the controller in one block: the pitch, where it ends, the X the
    /// tool starts from, the first cut and the full depth.
    /// </summary>
    [Fact]
    public void Threading_CannedCycleHandsThePassesToTheController()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Threading,
            new LatheParameters
            {
                TargetDiameter = 20, Pitch = 1.5, Length = 20, ThreadPasses = 4,
                ThreadMethod = ThreadMethod.CannedCycle,
            });

        program.IsValid.Should().BeTrue();
        program.Lines.Should().Contain("G76 P1.5 Z-20 I2 J0.46 K0.92");
        program.Lines.Should().NotContain(line => line.StartsWith("G33 ", StringComparison.Ordinal));
    }

    /// <summary>
    /// A thread is cut by the spindle's rotation and the feed together, so a speed that followed the
    /// diameter would change the pitch as it was being cut. Threading holds one speed whatever the
    /// spindle setting says.
    /// </summary>
    [Fact]
    public void Threading_HoldsTheSpindleAtOneSpeed()
    {
        LatheProgram program = _generator.Generate(LatheOperation.Threading,
            new LatheParameters
            {
                TargetDiameter = 20, Pitch = 1.5, Length = 20,
                SpindleMode = SpindleSpeedMode.ConstantSurface, SurfaceSpeed = 120, SpindleRpm = 700,
            });

        program.Lines.Should().Contain("M3 S700");
        program.Lines.Should().NotContain(line => line.StartsWith("G96", StringComparison.Ordinal),
            "a surface speed cannot be synchronised to a thread");
    }

    [Theory]
    [InlineData(0, 1.5, 20)]
    [InlineData(20, 0, 20)]
    [InlineData(20, 1.5, 0)]
    public void Threading_RefusesAPitchOrLengthThatCannotBeCut(double diameter, double pitch,
                                                               double length)
    {
        LatheProgram program = _generator.Generate(LatheOperation.Threading,
            new LatheParameters { TargetDiameter = diameter, Pitch = pitch, Length = length });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(LatheError.InvalidDimensions);
    }

    // ── Blocks, units and refusals ──────────────────────

    /// <summary>
    /// The program states the frame it was written in: millimetres (the wizard's numbers are mm), the
    /// XZ plane (a lathe works across X and along Z) and diameter mode (X is what a caliper reads).
    /// A controller left in another mode would read every number as something else.
    /// </summary>
    [Fact]
    public void EveryProgram_StatesItsUnitsPlaneAndDiameterMode()
    {
        foreach (LatheOperation operation in Enum.GetValues<LatheOperation>())
        {
            LatheProgram program = _generator.Generate(operation, new LatheParameters());

            program.IsValid.Should().BeTrue($"{operation} must generate with the defaults");
            program.Lines[0].Should().StartWith($"(Lathe wizard: {Description(operation)}",
                $"{operation}'s own description");
            program.Lines[1].Should().Be("G21", "millimetres: the wizard's numbers are mm");
            program.Lines[2].Should().Be("G90", "absolute moves: the operator's zero is the reference");
            program.Lines[3].Should().Be("G18", "the XZ plane");
            program.Lines[4].Should().Be("G7", "X is a diameter");
            program.Lines[^1].Should().Be("M30", "the program ends the run");
        }
    }

    /// <summary>
    /// The spindle is only started when a speed was asked for, and is stopped again by the program
    /// that started it. Left at zero the wizard keeps its hands off whatever the operator is running.
    /// </summary>
    [Fact]
    public void TheSpindle_IsOnlyTouchedWhenASpeedWasGiven()
    {
        LatheProgram silent = _generator.Generate(LatheOperation.Facing,
            new LatheParameters { SpindleRpm = 0 });

        silent.Lines.Should().NotContain(line => line.StartsWith("M3 ", StringComparison.Ordinal)
                                                 || line.StartsWith("M5", StringComparison.Ordinal));

        LatheProgram running = _generator.Generate(LatheOperation.Facing,
            new LatheParameters { SpindleRpm = 800 });

        running.Lines.Should().Contain("M3 S800");
        running.Lines[^2].Should().Be("M5", "the spindle stops before the program ends");
    }

    /// <summary>
    /// Constant surface speed asks for the ceiling as well as the speed: a small diameter asks for a
    /// high speed, and without the ceiling the chuck can be spun past what it is good for.
    /// </summary>
    [Fact]
    public void ConstantSurfaceSpeed_CarriesItsCeiling()
    {
        LatheProgram capped = _generator.Generate(LatheOperation.Turning,
            new LatheParameters
            {
                SpindleMode = SpindleSpeedMode.ConstantSurface, SurfaceSpeed = 120, MaxRpm = 2000,
            });

        capped.Lines.Should().Contain("G96 M3 S120 D2000");
        capped.Lines.Should().NotContain(line => line.StartsWith("M3 ", StringComparison.Ordinal),
            "the surface speed is what starts the spindle");

        LatheProgram uncapped = _generator.Generate(LatheOperation.Turning,
            new LatheParameters
            {
                SpindleMode = SpindleSpeedMode.ConstantSurface, SurfaceSpeed = 120, MaxRpm = 0,
            });

        uncapped.Lines.Should().Contain("G96 M3 S120");
    }

    /// <summary>
    /// The program is written with a dot, whatever the operator's culture writes numbers with: a
    /// German UI must not produce a program whose coordinates mean nothing to the controller.
    /// </summary>
    [Fact]
    public void TheProgram_IsWrittenInvariantly()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            LatheProgram program = _generator.Generate(LatheOperation.Facing,
                new LatheParameters { StockDiameter = 40.5, Depth = 1.5, StepDown = 1 });

            program.Lines.Should().NotContain(line => Regex.IsMatch(line, @"\d,\d"),
                "a decimal separator has to be a dot");
            program.Lines.Should().Contain("G0 Z-1.5");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    // ── Helpers ─────────────────────────────────────────

    /// <summary>Every X a move names.</summary>
    private static IEnumerable<double> CutX(LatheProgram program) =>
        program.Lines.SelectMany(line => Regex
            .Matches(line, @"X(-?\d+(?:\.\d+)?)")
            .Select(match => double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)));

    /// <summary>The opening comment's description, so the block assertion names what it expects.</summary>
    private static string Description(LatheOperation operation) => operation switch
    {
        LatheOperation.Facing => "face Ø40 to depth 1",
        LatheOperation.Turning => "turn Ø20-Ø20 over 20",
        LatheOperation.Profiling => "profile Ø20 over 20",
        LatheOperation.Grooving => "groove Ø30 wide 3 at 20",
        LatheOperation.Boring => "bore Ø20-Ø30 deep 20",
        _ => "thread M30x1.5 over 20",
    };
}
