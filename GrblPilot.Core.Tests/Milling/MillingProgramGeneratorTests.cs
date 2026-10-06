/*
 * MillingProgramGeneratorTests.cs - part of ioSender test library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Text.RegularExpressions;
using GrblPilot.Core.Milling;

namespace GrblPilot.Core.Tests.Milling;

/// <summary>
/// The milling wizard's CAM: the program each operation produces, and what it refuses to produce.
/// </summary>
/// <remarks>
/// The assertions are about the shape of the path — where the tool's centre is allowed to go, how deep
/// the last pass cuts, which feed a move carries — because those are the things that decide whether a
/// program cuts the part or the fixture. Nothing here needs a controller or a UI.
/// </remarks>
public class MillingProgramGeneratorTests
{
    private readonly MillingProgramGenerator _generator = new();

    // ── Facing ──────────────────────────────────────────

    /// <summary>
    /// Facing has to reach the whole area, so the tool's centre runs half a diameter past every edge —
    /// stopping at the boundary would leave a ridge of stock the tool's radius wide.
    /// </summary>
    [Fact]
    public void Face_ReachesHalfAToolPastEveryEdge()
    {
        MillingProgram program = _generator.Generate(MillingOperation.Face,
            new MillingParameters { Width = 10, Height = 4, ToolDiameter = 8, Depth = 1, StepDown = 1 });

        program.IsValid.Should().BeTrue();
        program.Lines.Should().Contain("G1 X14 F300", "half of a Ø8 tool past the 10mm edge");
        program.Lines.Should().Contain("G1 X-4 F300", "and the same on the other side");
        program.Lines.Should().Contain("G0 X-4 Y-4", "the first pass starts outside the corner");

        Values(program, 'Y').Should().Contain(-4).And.Contain(8,
            "the sweep covers Y out to 4 + half a tool");
        Values(program, 'X').Should().HaveCount(4 * 2, "two ends of each of the four passes");
    }

    /// <summary>
    /// Between passes the tool lifts to the safe height: at the area's edge it is cutting air, but a
    /// stepover move taken at depth would cut a slot in whatever surrounds the operator's area.
    /// </summary>
    [Fact]
    public void Face_LiftsBetweenPasses_SoAStepoverNeverCuts()
    {
        MillingProgram program = _generator.Generate(MillingOperation.Face,
            new MillingParameters { Width = 10, Height = 8, ToolDiameter = 4, Depth = 1, StepDown = 1 });

        // Every cutting move is preceded by a retract and a rapid to where it starts.
        for (int i = 0; i < program.Lines.Count; i++)
        {
            if (!program.Lines[i].StartsWith("G1 X", StringComparison.Ordinal))
                continue;

            program.Lines[i - 1].Should().Be("G1 Z-1 F100", "a cut follows a plunge");
            program.Lines[i - 2].Should().StartWith("G0 X", "which follows a rapid to the pass's start");
            program.Lines[i - 3].Should().Be("G0 Z5", "which follows the lift to the safe height");
        }

        program.Lines.Should().NotContain(line => line.StartsWith("G1 Y", StringComparison.Ordinal),
            "facing never steps over at depth");
    }

    /// <summary>
    /// A step-down that does not divide the depth leaves a thin final pass: the program has to cut to
    /// the depth it was asked for, not to the last whole multiple of the step.
    /// </summary>
    [Fact]
    public void Face_StepsDownToTheExactDepth()
    {
        MillingProgram program = _generator.Generate(MillingOperation.Face,
            new MillingParameters { Width = 20, Height = 10, ToolDiameter = 4, Depth = 2.5, StepDown = 1 });

        program.Passes.Should().Be(3, "1, 2 and the remaining 0.5");
        program.Depth.Should().Be(2.5);
        program.Lines.Should().Contain("G1 Z-1 F100");
        program.Lines.Should().Contain("G1 Z-2 F100");
        program.Lines.Should().Contain("G1 Z-2.5 F100");

        Cuts(program).Should().OnlyContain(z => z < 0, "the stock's top is Z0, so every cut is below it");
    }

    // ── Rectangular pocket ──────────────────────────────

    /// <summary>
    /// A pocket is bounded by its walls: the tool's centre stays half a diameter inside them, which is
    /// what makes the pocket come out to size rather than oversized.
    /// </summary>
    [Fact]
    public void RectangularPocket_KeepsTheToolInsideTheWalls()
    {
        MillingProgram program = _generator.Generate(MillingOperation.RectangularPocket,
            new MillingParameters
            {
                Width = 40, Height = 30, ToolDiameter = 6, Depth = 2, StepDown = 1, StepOverPercent = 50,
            });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(2);

        Values(program, 'X').Should().OnlyContain(x => x >= 3 - 1e-9 && x <= 37 + 1e-9,
            "the centre stays half of a Ø6 tool inside the 40mm width");
        Values(program, 'Y').Should().OnlyContain(y => y >= 3 - 1e-9 && y <= 27 + 1e-9);

        // The stepover runs at depth here — the walls bound it, and the material it crosses is cut.
        program.Lines.Should().Contain("G1 Y6", "the first stepover at depth");
    }

    /// <summary>
    /// The plunge sets the slow feed; the first cut of every level has to state the fast one, or the
    /// whole level would be milled at the plunge feed.
    /// </summary>
    [Fact]
    public void RectangularPocket_CutsAtTheCuttingFeed_NotThePlungeFeed()
    {
        MillingProgram program = _generator.Generate(MillingOperation.RectangularPocket,
            new MillingParameters
            {
                Width = 40, Height = 30, ToolDiameter = 6, Depth = 2, StepDown = 1,
                FeedRate = 300, PlungeFeedRate = 100,
            });

        int plunge = program.Lines.ToList().FindIndex(line => line == "G1 Z-2 F100");
        plunge.Should().BeGreaterThan(0, "the second level plunges to -2");

        program.Lines[plunge + 1].Should().Be("G1 X37 F300",
            "the cut after the plunge carries the cutting feed");
    }

    /// <summary>
    /// A pocket that is not wider than the tool cannot be cleared: the tool's centre could not reach
    /// the wall, so the corners would be left standing. Say so instead of cutting a slot.
    /// </summary>
    [Fact]
    public void RectangularPocket_RefusesAToolThatIsWiderThanThePocket()
    {
        MillingProgram program = _generator.Generate(MillingOperation.RectangularPocket,
            new MillingParameters { Width = 5, Height = 30, ToolDiameter = 6 });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(MillingError.ToolDoesNotFit);
        program.Lines.Should().BeEmpty("nothing is cut when the parameters cannot be cut");
    }

    // ── Round pocket (hole) ─────────────────────────────

    /// <summary>
    /// A round pocket is bored with an end mill: the tool ramps in on a helix and then widens with full
    /// circles, the last of which puts its centre half a diameter inside the wall.
    /// </summary>
    [Fact]
    public void CircularPocket_HelixesInAndWidensToTheWall()
    {
        MillingProgram program = _generator.Generate(MillingOperation.CircularPocket,
            new MillingParameters
            {
                Diameter = 20, ToolDiameter = 6, Depth = 2, StepDown = 1, StepOverPercent = 50,
                PlungeFeedRate = 100, FeedRate = 300,
            });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(2);

        // The entry: a full circle at the entry radius that also descends one step, at the plunge feed.
        program.Lines.Should().Contain("G2 X3 Y0 Z-1 I-3 J0 F100");
        program.Lines.Should().Contain("G2 X3 Y0 Z-2 I-3 J0 F100", "the second level ramps from -1");

        // Clockwise (climb milling inside a hole), widening out to 20/2 - 6/2 = 7.
        program.Lines.Should().Contain("G1 X6 Y0 F300");
        program.Lines.Should().Contain("G2 X6 Y0 I-6 J0");
        program.Lines.Should().Contain("G2 X7 Y0 I-7 J0");

        Values(program, 'X').Should().OnlyContain(x => x <= 7 + 1e-9,
            "no circle may reach past the wall");
    }

    /// <summary>
    /// A hole barely wider than the tool is still a hole: the first circle is clamped to where the wall
    /// is, so the tool does not swing out to its own radius and cut it oversized.
    /// </summary>
    [Fact]
    public void CircularPocket_ClampsToTheWallWhenTheToolNearlyFillsTheHole()
    {
        MillingProgram program = _generator.Generate(MillingOperation.CircularPocket,
            new MillingParameters { Diameter = 6.1, ToolDiameter = 6, Depth = 1, StepDown = 1 });

        program.IsValid.Should().BeTrue();
        Values(program, 'X').Should().OnlyContain(x => x <= 0.05 + 1e-9,
            "the wall is 0.05mm from the hole's edge, so that is as far as the centre may go");
    }

    [Fact]
    public void CircularPocket_RefusesAHoleNoWiderThanTheTool()
    {
        MillingProgram program = _generator.Generate(MillingOperation.CircularPocket,
            new MillingParameters { Diameter = 6, ToolDiameter = 6 });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(MillingError.ToolDoesNotFit);
    }

    // ── Blocks, units and refusals ──────────────────────

    /// <summary>
    /// The program states the units it was written in: the wizard's numbers are millimetres, so a
    /// controller left in inch mode has to be told, or every dimension would be read as 25.4 times
    /// bigger than it is.
    /// </summary>
    [Fact]
    public void EveryProgram_StatesItsUnitsPlaneAndAbsoluteMode()
    {
        foreach (MillingOperation operation in Enum.GetValues<MillingOperation>())
        {
            MillingProgram program = _generator.Generate(operation, new MillingParameters());

            program.IsValid.Should().BeTrue($"{operation} must generate with the defaults");
            program.Lines[0].Should().StartWith($"(Milling wizard: {Description(operation)}",
                $"{operation}'s own description");
            program.Lines[1].Should().Be("G21", "millimetres: the wizard's numbers are mm");
            program.Lines[2].Should().Be("G90", "absolute moves: the operator's zero is the reference");
            program.Lines[3].Should().Be("G17", "the XY plane");
            program.Lines[^1].Should().Be("M30", "the program ends the run");
        }
    }

    /// <summary>
    /// The spindle is only started when a speed was asked for, and is stopped again by the program that
    /// started it. Left at zero the wizard keeps its hands off whatever the operator is running.
    /// </summary>
    [Fact]
    public void TheSpindle_IsOnlyTouchedWhenASpeedWasGiven()
    {
        MillingProgram silent = _generator.Generate(MillingOperation.Face, new MillingParameters());
        silent.Lines.Should().NotContain(line => line.StartsWith("M3 ", StringComparison.Ordinal)
                                                 || line.StartsWith("M5", StringComparison.Ordinal));

        MillingProgram running = _generator.Generate(MillingOperation.Face,
            new MillingParameters { SpindleRpm = 1000 });

        running.Lines.Should().Contain("M3 S1000");
        running.Lines.Should().Contain("M5");
        running.Lines[^2].Should().Be("M5", "the spindle stops before the program ends");
    }

    /// <summary>
    /// The program is written with a dot, whatever the operator's culture writes numbers with: a German
    /// UI must not produce a program whose coordinates mean nothing to the controller.
    /// </summary>
    [Fact]
    public void TheProgram_IsWrittenInvariantly()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;

        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            MillingProgram program = _generator.Generate(MillingOperation.Face,
                new MillingParameters { Width = 10.5, Height = 4, ToolDiameter = 4, Depth = 1.5 });

            program.Lines.Should().NotContain(line => Regex.IsMatch(line, @"\d,\d"),
                "a decimal separator has to be a dot");
            program.Lines.Should().Contain("G1 Z-1.5 F100");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// A dimension that is zero or negative is not a cut: it would produce a program that mills nothing
    /// at best, and at worst a move nobody asked for.
    /// </summary>
    [Theory]
    [InlineData(0, 50, 2, 1)]
    [InlineData(100, 0, 2, 1)]
    [InlineData(100, 50, 0, 1)]
    [InlineData(100, 50, 2, 0)]
    public void Face_RefusesDimensionsThatCannotBeCut(double width, double height, double depth,
                                                      double stepDown)
    {
        MillingProgram program = _generator.Generate(MillingOperation.Face,
            new MillingParameters { Width = width, Height = height, Depth = depth, StepDown = stepDown });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(MillingError.InvalidDimensions);
        program.Lines.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void CircularPocket_RefusesADiameterThatCannotBeCut(double diameter)
    {
        MillingProgram program = _generator.Generate(MillingOperation.CircularPocket,
            new MillingParameters { Diameter = diameter });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(MillingError.InvalidDimensions);
    }

    // ── Slot ────────────────────────────────────────────

    /// <summary>
    /// A slot is as wide as the tool it is cut with, so one plunge at the zero and one straight feed its
    /// length opens it; a wider slot is a different tool, which is how a slot is cut by hand.
    /// </summary>
    [Fact]
    public void Slot_PlungesAtTheZero_AndFeedsItsLength()
    {
        MillingProgram program = _generator.Generate(MillingOperation.Slot,
            new MillingParameters { SlotLength = 25, Depth = 2, StepDown = 1, ToolDiameter = 6 });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(2, "1 and 2mm down");
        program.Lines.Should().Contain("G0 X0 Y0", "the slot starts at the operator's zero");
        program.Lines.Should().Contain("G1 X25 F300", "and runs along X the length it was asked for");

        program.Lines.Where(line => line.StartsWith("G1 ", StringComparison.Ordinal))
            .Should().OnlyContain(line => !line.Contains(" Y", StringComparison.Ordinal),
                "a slot one tool wide is cut with no Y movement at all");
    }

    // ── Contour ─────────────────────────────────────────

    /// <summary>
    /// The contour runs round the outside of the part with the tool's centre a radius clear of every
    /// wall, so the cut lands on the part's own outline rather than inside it.
    /// </summary>
    [Fact]
    public void Contour_RunsRoundTheOutside_ARadiusClearOfEveryWall()
    {
        MillingProgram program = _generator.Generate(MillingOperation.Contour,
            new MillingParameters { Width = 40, Height = 20, ToolDiameter = 8, Depth = 1, StepDown = 1 });

        program.IsValid.Should().BeTrue();
        program.Lines.Should().Contain("G0 X-4 Y-4", "a Ø8 tool stands 4mm clear of the corner");
        program.Lines.Should().Contain("G1 X44 Y-4 F300", "the far corner is 4mm past the part's edge too");
        program.Lines.Should().Contain("G1 X44 Y24");
        program.Lines.Should().Contain("G1 X-4 Y24");
        program.Lines.Should().Contain("G1 X-4 Y-4", "and it closes back on the corner it started from");
    }

    // ── Drilling ────────────────────────────────────────

    /// <summary>
    /// A drilling pecks, coming back out to the safe height between pecks so the chips clear — written
    /// out long-hand, because a canned cycle is in some Grbl builds and not in others.
    /// </summary>
    [Fact]
    public void Drill_PecksAndClearsTheChips()
    {
        MillingProgram program = _generator.Generate(MillingOperation.Drill,
            new MillingParameters { PeckDepth = 2, Depth = 5, PlungeFeedRate = 100 });

        program.IsValid.Should().BeTrue();
        program.Passes.Should().Be(3, "5mm of pecks at 2mm a peck");
        program.Lines.Should().Contain("G0 X0 Y0", "the hole is at the operator's own zero");

        Cuts(program).Should().Equal(new[] { -2.0, -4.0, -5.0 }, "each peck reaches its own depth");
        program.Lines.Count(line => line == "G0 Z5").Should().Be(5,
            "clear before the first peck, after each of the three, and once more at the end of the program");
        program.Lines.Should().NotContain(line => line.Contains("G81", StringComparison.Ordinal)
                                                  || line.Contains("G83", StringComparison.Ordinal),
            "no canned cycle is handed to the controller");
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(2, 0)]
    public void Drill_RefusesWhatCannotBeCut(double depth, double peckDepth)
    {
        MillingProgram program = _generator.Generate(MillingOperation.Drill,
            new MillingParameters { Depth = depth, PeckDepth = peckDepth });

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(MillingError.InvalidDimensions);
        program.Lines.Should().BeEmpty("nothing is cut when the parameters cannot be cut");
    }

    // ── Helpers ─────────────────────────────────────────

    /// <summary>Every X (or Y) value a program's move blocks name.</summary>
    private static IEnumerable<double> Values(MillingProgram program, char axis) =>
        program.Lines.SelectMany(line => Regex
            .Matches(line, $@"{axis}(-?\d+(?:\.\d+)?)")
            .Select(match => double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)));

    /// <summary>Every Z value a cutting move (<c>G1</c>) names.</summary>
    private static IEnumerable<double> Cuts(MillingProgram program) =>
        program.Lines
            .Where(line => line.StartsWith("G1 Z", StringComparison.Ordinal))
            .Select(line => double.Parse(line[4..].Split(' ')[0], CultureInfo.InvariantCulture));

    /// <summary>The opening comment's description, so the block assertion names what it expects.</summary>
    private static string Description(MillingOperation operation) => operation switch
    {
        MillingOperation.Face => "face 100x50",
        MillingOperation.RectangularPocket => "pocket 100x50",
        MillingOperation.CircularPocket => "round pocket 20",
        MillingOperation.Slot => "slot 30 long",
        MillingOperation.Contour => "contour 100x50",
        _ => "drill Ø6 deep 2",
    };
}
