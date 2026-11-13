/*
 * SerpentineAirRunTests.cs - part of GrblPilot real-hardware tests
 *
 * The long air-run program checks out without a machine: the same pre-flight the console uses
 * accepts it, every block stays inside the cleared box, and the program is the same every time.
 * These run in the ordinary (ungated) test pass; the streaming itself is
 * LongStreamRealMachineTests.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Text.RegularExpressions;
using GrblPilot.Core.Lathe;

namespace GrblPilot.RealMachineTests;

public class SerpentineAirRunTests
{
    /// <summary>A motion block: G0 or G1 and its words.</summary>
    private static readonly Regex Motion = new(
        @"^G(?<g>[01])\s(?<words>.+)$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>One word of a block, letter and number.</summary>
    private static readonly Regex Word = new(
        @"(?<letter>[A-Z])(?<value>-?\d+(?:\.\d+)?)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    [Fact]
    public void The_long_air_run_passes_the_pre_flight_the_console_uses()
    {
        LatheProgram program = SerpentineAirRun.Build();

        program.IsValid.Should().BeTrue($"the long program must be valid, was {program.Error}");
        program.Lines.Count.Should().BeGreaterThan(500,
            "the face-and-turn air run was 18 lines and never waited on the planner; a pause has to " +
            "land while the sender is still streaming");
        program.Lines.Should().NotContain(line => ForbiddenWord(line),
            "an air run leaves the spindle, the coolant and the tool alone");

        LatheAirRun.Refusals(program, LatheAirRunEnvelope.Standard).Should().BeEmpty(
            "a program outside the cleared box must be refused before it is sent");
    }

    [Fact]
    public void Every_block_moves_one_axis_and_stays_inside_the_cleared_box()
    {
        List<(int G, double? X, double? Z)> moves = Moves(SerpentineAirRun.Build());

        moves.Should().HaveCount(SerpentineAirRun.SweepBlocks * SerpentineAirRun.Passes +
                                 SerpentineAirRun.Passes,
            "one sweep of blocks per pass, plus the block that steps Z");

        moves.Count(m => m.G == 0).Should().Be(SerpentineAirRun.Passes, "Z is stepped with a rapid");
        moves.Count(m => m.G == 1).Should().Be(SerpentineAirRun.SweepBlocks * SerpentineAirRun.Passes);

        // The first block places the tool at the corner; every sweep block moves exactly one axis, so
        // the planner blends them instead of stopping at each one.
        moves.Skip(1).Where(m => (m.X is null) == (m.Z is null)).Should().BeEmpty(
            "a sweep block moves X or Z, never both");

        moves.Select(m => m.X).OfType<double>().Should().OnlyContain(x => x >= SerpentineAirRun.MinX &&
                                                                        x <= SerpentineAirRun.MaxX);
        moves.Select(m => m.Z).OfType<double>().Should().OnlyContain(z => z >= SerpentineAirRun.MinZ &&
                                                                        z <= SerpentineAirRun.MaxZ);

        moves.Select(m => m.X).OfType<double>().Min().Should().Be(SerpentineAirRun.MinX);
        moves.Select(m => m.X).OfType<double>().Max().Should().Be(SerpentineAirRun.MaxX);
        moves.Select(m => m.Z).OfType<double>().Min().Should().Be(SerpentineAirRun.MinZ);
        moves.Select(m => m.Z).OfType<double>().Max().Should().Be(SerpentineAirRun.MaxZ);
    }

    [Fact]
    public void The_program_is_the_same_every_time_and_lasts_about_a_minute()
    {
        SerpentineAirRun.Build().Lines.Should().Equal(SerpentineAirRun.Build().Lines,
            "the run must not depend on anything but its constants");

        SerpentineAirRun.SweepBlocks.Should().Be(72);
        SerpentineAirRun.Passes.Should().Be(11);
        SerpentineAirRun.ProgramLengthMm.Should().Be(396);
        SerpentineAirRun.MachineTravelMm.Should().Be(198, "G7 halves every X word");
        SerpentineAirRun.PlannedSeconds.Should().BeInRange(25, 35,
            "long enough that a pause lands mid-stream, short enough for an operator to stand at the stop");
    }

    /// <summary>Every motion block of a program, with the axis words it carries.</summary>
    private static List<(int G, double? X, double? Z)> Moves(LatheProgram program)
    {
        var moves = new List<(int G, double? X, double? Z)>();

        foreach (string line in program.Lines)
        {
            Match motion = Motion.Match(line.Trim());

            if (!motion.Success)
                continue;

            int g = int.Parse(motion.Groups["g"].Value, CultureInfo.InvariantCulture);
            double? x = null;
            double? z = null;

            foreach (Match word in Word.Matches(motion.Groups["words"].Value))
            {
                double value = double.Parse(word.Groups["value"].Value, NumberStyles.Float,
                                            CultureInfo.InvariantCulture);

                switch (word.Groups["letter"].Value)
                {
                    case "X":
                        x = value;
                        break;

                    case "Z":
                        z = value;
                        break;

                    case "F":
                        // The feed is modal and carried by the first sweep block; it moves nothing.
                        break;

                    default:
                        Assert.Fail($"'{line}' moves an axis the air run does not use");
                        break;
                }
            }

            moves.Add((g, x, z));
        }

        return moves;
    }

    /// <summary>Anything that would switch something on: M3/M4 (spindle), M6 (tool), M7/M8 (coolant).</summary>
    private static bool ForbiddenWord(string line)
    {
        foreach (Match word in Word.Matches(line))
        {
            if (word.Groups["letter"].Value == "M" &&
                word.Groups["value"].Value is "3" or "4" or "6" or "7" or "8")
                return true;
        }

        return false;
    }
}
