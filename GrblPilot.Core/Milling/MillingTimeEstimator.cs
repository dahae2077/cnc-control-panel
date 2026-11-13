/*
 * MillingTimeEstimator.cs - part of ioSender Core library
 *
 * How long a generated program should take, read from the moves it contains.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Milling;

/// <summary>
/// Estimates a generated program's running time from its own GCode moves.
/// </summary>
/// <remarks>
/// <para>
/// The console says "약 6분입니다" before the operator commits, and the number has to come from the
/// program that will actually run — a second path-length calculation beside the generator would drift
/// from it. Reading the finished lines keeps one source of truth.
/// </para>
/// <para>
/// Rapids are costed at a nominal 3000 mm/min and cutting moves at the feed in force (the program's
/// <c>F</c> words, modal), which is deliberately rough: the estimate is for deciding whether to start,
/// not for cycle-time accounting. A tool-change stop is counted as fifteen seconds.
/// </para>
/// </remarks>
public static class MillingTimeEstimator
{
    /// <summary>Nominal rapid rate, in millimetres per minute.</summary>
    private const double RapidFeed = 3000;

    /// <summary>Feed used before the program names one, in millimetres per minute.</summary>
    private const double DefaultFeed = 100;

    /// <summary>Time allowed for one tool-change stop, in seconds.</summary>
    private const double ToolChangeSeconds = 15;

    /// <summary>Adds up the time the program's moves take.</summary>
    /// <param name="lines">The generated program, one block per line.</param>
    public static TimeSpan Estimate(IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        double x = 0, y = 0, z = 0;
        double feed = DefaultFeed;
        double seconds = 0;

        foreach (string raw in lines)
        {
            string line = (raw ?? string.Empty).Trim();

            if (line.Length == 0 || line[0] == '(')
                continue;

            if (IsWord(line, "M0"))
            {
                seconds += ToolChangeSeconds;
                continue;
            }

            bool rapid = IsWord(line, "G0");
            bool cutting = IsWord(line, "G1");
            bool arc = IsWord(line, "G2") || IsWord(line, "G3");

            if (!rapid && !cutting && !arc)
                continue;

            double nx = x, ny = y, nz = z;
            double? namedFeed = null;
            double i = 0, j = 0;

            foreach (string word in line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (word.Length < 2)
                    continue;

                if (!double.TryParse(word[1..], NumberStyles.Float, CultureInfo.InvariantCulture,
                                     out double value))
                    continue;

                switch (word[0])
                {
                    case 'X': nx = value; break;
                    case 'Y': ny = value; break;
                    case 'Z': nz = value; break;
                    case 'F': namedFeed = value; break;
                    case 'I': i = value; break;
                    case 'J': j = value; break;
                }
            }

            if (namedFeed is double named && named > 0)
                feed = named;

            double distance;

            if (arc)
            {
                double radius = Math.Sqrt(i * i + j * j);
                bool fullCircle = Math.Abs(nx - x) < 1e-9 && Math.Abs(ny - y) < 1e-9;

                distance = fullCircle && radius > 0
                    ? 2.0 * Math.PI * radius
                    : Math.Sqrt((nx - x) * (nx - x) + (ny - y) * (ny - y));
            }
            else
            {
                distance = Math.Sqrt((nx - x) * (nx - x)
                                     + (ny - y) * (ny - y)
                                     + (nz - z) * (nz - z));
            }

            double speed = rapid ? RapidFeed : feed;

            if (speed > 0)
                seconds += distance / speed * 60.0;

            x = nx;
            y = ny;
            z = nz;
        }

        return TimeSpan.FromSeconds(Math.Max(0, seconds));
    }

    /// <summary>Whether the line begins with this word and nothing else runs into it.</summary>
    private static bool IsWord(string line, string word) =>
        line.Equals(word, StringComparison.Ordinal)
        || line.StartsWith(word + " ", StringComparison.Ordinal);
}
