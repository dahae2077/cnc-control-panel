/*
 * MillingAirRun.cs - part of ioSender Core library
 *
 * The program that traces a job above the stock, so the tool's road is seen before it is cut.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Text.RegularExpressions;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Milling;

/// <summary>
/// Builds the air-run program for a job: the same paths, lifted clear of the stock, with the spindle
/// left alone.
/// </summary>
/// <remarks>
/// <para>
/// The air run is the operator's one look at where the tool is going without the work being touched, so
/// it has to be the job's own program and not an approximation of it: the paths, the order and the
/// tool-change stops are the generated program's, and only the height changes. Lifting every Z word by
/// the job's depth plus the air-run height puts the deepest pass <see cref="DefaultHeight"/> above the
/// stock's top, which keeps the shape of the cut readable ("it goes down this far") while nothing can
/// reach the work.
/// </para>
/// <para>
/// The spindle is forced to manual for the traced program: an air run with the cutter turning is a cut
/// waiting to happen, and the operator starts the spindle by hand anyway
/// (<see cref="MillingSpindleControl.Manual"/> is the shipped policy). A program that carries no
/// <c>M3</c>/<c>M5</c> cannot turn it on or off behind the operator's back.
/// </para>
/// </remarks>
public static class MillingAirRun
{
    /// <summary>Height the traced path runs above the stock's top, in millimetres.</summary>
    public const double DefaultHeight = 10;

    /// <summary>Digits kept when a lifted value is written out.</summary>
    private const string NumberFormat = "0.###";

    /// <summary>One GCode word: a letter and its number, ignoring the spaces between them.</summary>
    private static readonly Regex Word = new(
        @"(?<letter>[A-Za-z])\s*(?<value>-?\d*\.?\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>A comment between brackets, or from a semicolon to the end of the line.</summary>
    private static readonly Regex Comment = new(
        @"\([^)]*\)|;.*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>G codes that move the machine outside the program's own work coordinates.</summary>
    private static readonly Dictionary<int, string> ForbiddenG = new()
    {
        [7] = "diameter mode is a lathe frame, not a milling one",
        [8] = "radius mode is a lathe frame, not a milling one",
        [10] = "writing a work offset mid-program moves the frame under the tool",
        [18] = "the XZ plane is a lathe plane",
        [19] = "the YZ plane is not part of a milling program",
        [28] = "homing a machine is not part of an air run",
        [30] = "returning through a stored position is not part of an air run",
        [53] = "machine coordinates move outside the work envelope",
        [91] = "an air run checks absolute moves only",
        [92] = "a coordinate offset moves the frame under the tool",
    };

    /// <summary>M codes that switch something on that an air run must leave alone.</summary>
    private static readonly Dictionary<int, string> ForbiddenM = new()
    {
        [3] = "the spindle would start",
        [4] = "the spindle would start",
        [6] = "changing tools is the operator's step, not the program's",
        [7] = "coolant would start",
        [8] = "coolant would start",
    };

    /// <summary>
    /// Builds the job's air-run program: every operation in cutting order, every Z lifted so the deepest
    /// cut runs <paramref name="height"/> above the stock's top, and no spindle command.
    /// </summary>
    /// <param name="job">The job whose paths are traced.</param>
    /// <param name="generator">The CAM the job's own program comes from.</param>
    /// <param name="height">Clearance above the stock's top, in millimetres.</param>
    /// <returns>The lifted program, or the generator's refusal when the job cannot be cut at all.</returns>
    public static MillingProgram Program(MillingJob job, IMillingProgramGenerator generator,
                                         double height = DefaultHeight)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(generator);

        if (height < 0)
            throw new ArgumentOutOfRangeException(nameof(height), height, "The air run cannot be below the stock.");

        MillingProgram program = generator.Generate(job with { SpindleControl = MillingSpindleControl.Manual });

        return program.IsValid ? Lift(program, height) : program;
    }

    /// <summary>
    /// Lifts a program's Z words by its own depth plus <paramref name="height"/>, so its deepest pass runs
    /// that far above Z0 (the stock's top).
    /// </summary>
    /// <param name="program">The program to trace.</param>
    /// <param name="height">Clearance above the stock's top, in millimetres.</param>
    public static MillingProgram Lift(MillingProgram program, double height)
    {
        ArgumentNullException.ThrowIfNull(program);

        if (!program.IsValid)
            return program;

        // The deepest move is at -Depth; lifting by Depth + height puts it at +height, and every shallower
        // move above that by the difference the program itself had.
        double shift = program.Depth + height;

        var lifted = new List<string>(program.Lines.Count);

        foreach (string line in program.Lines)
            lifted.Add(Lift(line, shift));

        return MillingProgram.Valid(lifted, program.Passes, program.Depth,
            program.Operations, program.ToolChanges);
    }

    /// <summary>
    /// One line with its Z word lifted. A comment keeps its text; every other word is left alone, so an
    /// arc's <c>I</c>/<c>J</c> and the feeds are the program's own.
    /// </summary>
    private static string Lift(string line, double shift)
    {
        if (line.Length == 0 || line[0] is '(' or ';')
            return line;

        string[] words = line.Split(' ');

        for (int i = 0; i < words.Length; i++)
        {
            if (words[i].Length > 1
                && (words[i][0] is 'Z' or 'z')
                && double.TryParse(words[i][1..], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
            {
                words[i] = "Z" + Value(z + shift);
            }
        }

        return string.Join(' ', words);
    }

    /// <summary>A lifted value as the program writes numbers: invariant, and never "-0".</summary>
    private static string Value(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);

    /// <summary>The box the traced program may move in, in work coordinates.</summary>
    /// <param name="job">The job whose operations are measured.</param>
    /// <param name="height">Clearance above the stock's top, in millimetres.</param>
    /// <remarks>
    /// The job's own envelope (<see cref="MillingSafety.EnvelopeOf"/>) with every height lifted by the
    /// same amount the program lifts its Z words — so the box is the one the air run actually travels,
    /// not the cut's. The top is the highest safe height the operations retract to, lifted as well.
    /// </remarks>
    public static MillingEnvelope Box(MillingJob job, double height = DefaultHeight)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (height < 0)
            throw new ArgumentOutOfRangeException(nameof(height), height, "The air run cannot be below the stock.");

        MillingEnvelope box = MillingSafety.EnvelopeOf(job);
        double shift = job.MaxDepth + height;
        double top = box.MaxZ;

        foreach (MillingOperationSpec spec in job.Operations)
            top = Math.Max(top, spec.Parameters.SafeZ);

        return box with { MinZ = box.MinZ + shift, MaxZ = top + shift };
    }

    /// <summary>
    /// Everything that keeps the program from being an air run, one sentence per problem; empty when it
    /// may be sent.
    /// </summary>
    /// <param name="program">The traced program about to be streamed.</param>
    /// <param name="box">The work-coordinate box the operator has cleared — <see cref="Box"/>.</param>
    public static IReadOnlyList<string> Refusals(MillingProgram program, MillingEnvelope box)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(box);

        var refusals = new List<string>();

        for (int i = 0; i < program.Lines.Count; i++)
        {
            string line = Comment.Replace(program.Lines[i], string.Empty).Trim();

            if (line.Length == 0)
                continue;

            string where = $"line {i + 1}";
            var words = Words(line);

            if (line.StartsWith('$') || line.Contains('%'))
            {
                refusals.Add($"{where}: '{line}' is a command, not a program block");
                continue;
            }

            CheckForbiddenGs(words, where, refusals);
            CheckForbiddenMs(words, where, refusals);
            CheckOtherAxes(words, where, refusals);
            CheckBox(words, box, where, refusals);
        }

        return refusals;
    }

    /// <summary>
    /// The program that puts the tool back where the run started, or nothing when the start position is
    /// not finite.
    /// </summary>
    /// <param name="startWork">The work position read before the run.</param>
    /// <remarks>
    /// Z is restored first and X/Y second, so the tool comes down over its own spot rather than sweeping
    /// across the work at the height it stopped at. The plane is named (<c>G17</c>) because the air run
    /// may have followed a program that set another one.
    /// </remarks>
    public static IReadOnlyList<string> ReturnProgram(Point6D startWork)
    {
        if (!double.IsFinite(startWork.X) || !double.IsFinite(startWork.Y) || !double.IsFinite(startWork.Z))
            return [];

        return
        [
            "G21",
            "G90",
            "G17",
            FormattableString.Invariant($"G0 Z{startWork.Z:0.###}"),
            FormattableString.Invariant($"G0 X{startWork.X:0.###} Y{startWork.Y:0.###}"),
            "M30",
        ];
    }

    /// <summary>Every word of one block, as letter/value pairs.</summary>
    private static List<(char Letter, double Value)> Words(string line)
    {
        var words = new List<(char, double)>();

        foreach (Match match in Word.Matches(line))
        {
            if (double.TryParse(match.Groups["value"].Value, NumberStyles.Float,
                                CultureInfo.InvariantCulture, out double value))
                words.Add((char.ToUpperInvariant(match.Groups["letter"].Value[0]), value));
        }

        return words;
    }

    private static void CheckForbiddenGs(List<(char Letter, double Value)> words, string where,
                                         List<string> refusals)
    {
        foreach ((char letter, double value) in words)
        {
            if (letter == 'G' && ForbiddenG.TryGetValue((int)value, out string? why))
                refusals.Add($"{where}: G{value:0} is outside an air run — {why}");
        }
    }

    private static void CheckForbiddenMs(List<(char Letter, double Value)> words, string where,
                                         List<string> refusals)
    {
        foreach ((char letter, double value) in words)
        {
            if (letter == 'M' && ForbiddenM.TryGetValue((int)value, out string? why))
                refusals.Add($"{where}: M{value:0} is outside an air run — {why}");
        }
    }

    private static void CheckOtherAxes(List<(char Letter, double Value)> words, string where,
                                       List<string> refusals)
    {
        foreach ((char letter, _) in words)
        {
            if ("ABCUVW".Contains(letter))
                refusals.Add($"{where}: {letter} moves an axis the milling program does not use");
        }
    }

    private static void CheckBox(List<(char Letter, double Value)> words, MillingEnvelope box, string where,
                                 List<string> refusals)
    {
        // Every axis word is checked, not only lines that name a G code: a block that carries an axis
        // moves under the modal motion that is already in force.
        foreach ((char letter, double value) in words)
        {
            switch (letter)
            {
                case 'X' when value < box.MinX || value > box.MaxX:
                    refusals.Add($"{where}: X{value:0.###} leaves the cleared box " +
                                 $"X{box.MinX:0.###}..{box.MaxX:0.###}");
                    break;

                case 'Y' when value < box.MinY || value > box.MaxY:
                    refusals.Add($"{where}: Y{value:0.###} leaves the cleared box " +
                                 $"Y{box.MinY:0.###}..{box.MaxY:0.###}");
                    break;

                case 'Z' when value < box.MinZ || value > box.MaxZ:
                    refusals.Add($"{where}: Z{value:0.###} leaves the cleared box " +
                                 $"Z{box.MinZ:0.###}..{box.MaxZ:0.###}");
                    break;
            }
        }
    }
}
