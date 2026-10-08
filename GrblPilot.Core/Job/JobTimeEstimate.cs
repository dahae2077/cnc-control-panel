/*
 * JobTimeEstimate.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Job;

/// <summary>
/// How long a program is expected to take, line by line.
/// <para>
/// What is in here is the work the program <b>describes</b> — distance at the feed rate it programmed —
/// not a measurement of the machine: acceleration, dwells, spindle spin-up and a manual tool change are
/// not in it. What it is good for is <b>weight</b>: which lines are cheap and which are expensive, so a
/// prediction of what is left can be built from how far the program has got instead of from a plain
/// percentage of its lines.
/// </para>
/// <para>
/// Cumulative sums are precomputed, so <see cref="SecondsBefore"/> is a constant-time lookup on the hot
/// path (it is asked once per completed line).
/// </para>
/// </summary>
public sealed class JobTimeEstimate
{
    /// <summary>An estimate for a program with no lines.</summary>
    public static JobTimeEstimate Empty { get; } = new([]);

    /// <summary>
    /// An estimate that gives every line the same weight.
    /// </summary>
    /// <remarks>
    /// Used when the program describes no motion this model can time (comments, dwells, a bare list of
    /// commands): the prediction then says what a plain progress percentage would say, instead of
    /// having nothing at all to answer with.
    /// </remarks>
    public static JobTimeEstimate Uniform(int lineCount) =>
        new(Enumerable.Repeat(1d, Math.Max(0, lineCount)));

    /// <summary>Seconds of work before each line: <c>_prefix[i]</c> covers lines <c>0..i-1</c>.</summary>
    private readonly double[] _prefix;

    /// <param name="lineSeconds">Seconds of work per line, in program order. Negative entries are read as none.</param>
    public JobTimeEstimate(IEnumerable<double> lineSeconds)
    {
        ArgumentNullException.ThrowIfNull(lineSeconds);

        double[] seconds = lineSeconds as double[] ?? lineSeconds.ToArray();
        _prefix = new double[seconds.Length + 1];

        for (int i = 0; i < seconds.Length; i++)
            _prefix[i + 1] = _prefix[i] + (seconds[i] > 0d ? seconds[i] : 0d);
    }

    /// <summary>Number of lines the estimate covers.</summary>
    public int LineCount => _prefix.Length - 1;

    /// <summary>Expected run time of the whole program, in seconds.</summary>
    public double TotalSeconds => _prefix[^1];

    /// <summary>
    /// Expected run time of the first <paramref name="completedLines"/> lines, in seconds — how much of
    /// the program's work is behind the machine. Counts outside the program are clamped.
    /// </summary>
    public double SecondsBefore(int completedLines) => _prefix[Math.Clamp(completedLines, 0, LineCount)];
}
