/*
 * LatheAirRun.cs - part of ioSender Core library
 *
 * The two things an air run needs that a normal program does not: a box the motion may not leave,
 * and the program that puts the tool back where the run started.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Text.RegularExpressions;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Lathe;

/// <summary>
/// The work-coordinate box an air run may move in, and a name for the run that the operator can read.
/// </summary>
/// <remarks>
/// X is in the program's own <b>diameter</b> mode (<c>G7</c>), the same number the wizard writes; Z is
/// the distance along the bed. An air run exists to move the same program the console built, so the
/// box is stated in the program's units rather than converted to radii here.
/// </remarks>
public sealed record LatheAirRunEnvelope(double MinX, double MaxX, double MinZ, double MaxZ)
{
    /// <summary>The box a face-and-turn air run is expected to stay in, in millimetres.</summary>
    public static LatheAirRunEnvelope Standard { get; } = new(MinX: -1, MaxX: 40, MinZ: -25, MaxZ: 10);
}

/// <summary>
/// What makes a program safe to run through the air: no spindle, no coolant, no other axis, and every
/// motion inside a box the operator has cleared.
/// </summary>
/// <remarks>
/// <para>
/// This is a <b>pre-flight</b>: it reads the program the console produced and says what is wrong with
/// it before a single line is sent. It is not a runtime guard — an air run is still a physical move,
/// and the operator is the one who clears the machine and stays at the stop.
/// </para>
/// <para>
/// The return program is separate because the lathe program ends where the cut ended. It switches
/// back to radius mode (<c>G8</c>) before the move: the start position is read in the same mode, so
/// the return is in the numbers the controller reported rather than in diameters.
/// </para>
/// </remarks>
public static class LatheAirRun
{
    /// <summary>One GCode word: a letter and its number, ignoring the spaces between them.</summary>
    private static readonly Regex Word = new(
        @"(?<letter>[A-Za-z])\s*(?<value>-?\d*\.?\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>A comment between brackets, or from a semicolon to the end of the line.</summary>
    private static readonly Regex Comment = new(
        @"\([^)]*\)|;.*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>M codes that switch something on that an air run must leave alone.</summary>
    private static readonly Dictionary<int, string> ForbiddenM = new()
    {
        [3] = "the spindle would start",
        [4] = "the spindle would start",
        [6] = "a tool change is not part of an air run",
        [7] = "coolant would start",
        [8] = "coolant would start",
    };

    /// <summary>G codes that move the machine outside the program's own work coordinates.</summary>
    private static readonly Dictionary<int, string> ForbiddenG = new()
    {
        [28] = "homing a machine is not part of an air run",
        [30] = "returning through a stored position is not part of an air run",
        [53] = "machine coordinates move outside the work envelope",
        [91] = "an air run checks absolute moves only",
    };

    /// <summary>
    /// Everything that keeps the program from being an air run, one sentence per problem; empty when
    /// it may be sent.
    /// </summary>
    /// <param name="program">The program the console produced.</param>
    /// <param name="envelope">The work-coordinate box the operator has cleared.</param>
    public static IReadOnlyList<string> Refusals(LatheProgram program, LatheAirRunEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(envelope);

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
            CheckEnvelope(words, envelope, where, refusals);
        }

        return refusals;
    }

    /// <summary>
    /// The program that puts the tool back at the start of the run, in radius mode, or nothing when
    /// the start position is not finite.
    /// </summary>
    /// <param name="startWork">The work position read before the run (radius mode, as reported).</param>
    public static IReadOnlyList<string> ReturnProgram(Point6D startWork)
    {
        if (!double.IsFinite(startWork.X) || !double.IsFinite(startWork.Z))
            return [];

        return
        [
            "G21",
            "G90",
            "G18",
            "G8",
            FormattableString.Invariant($"G0 X{startWork.X:0.###} Z{startWork.Z:0.###}"),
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
            if ("YABCUVW".Contains(letter))
                refusals.Add($"{where}: {letter} moves an axis the lathe program does not use");
        }
    }

    private static void CheckEnvelope(List<(char Letter, double Value)> words, LatheAirRunEnvelope envelope,
                                      string where, List<string> refusals)
    {
        bool moves = words.Any(w => w.Letter == 'G' && w.Value is 0 or 1 or 2 or 3);

        if (!moves)
            return;

        foreach ((char letter, double value) in words)
        {
            if (letter == 'X' && (value < envelope.MinX || value > envelope.MaxX))
                refusals.Add($"{where}: X{value:0.###} leaves the cleared box " +
                             $"X{envelope.MinX:0.###}..{envelope.MaxX:0.###}");

            if (letter == 'Z' && (value < envelope.MinZ || value > envelope.MaxZ))
                refusals.Add($"{where}: Z{value:0.###} leaves the cleared box " +
                             $"Z{envelope.MinZ:0.###}..{envelope.MaxZ:0.###}");
        }
    }
}
