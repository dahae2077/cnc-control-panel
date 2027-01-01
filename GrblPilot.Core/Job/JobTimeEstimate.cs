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

    /// <summary>Seconds of feed (cutting) work before each line.</summary>
    private readonly double[] _feedPrefix;

    /// <summary>Seconds of rapid (G0) work before each line.</summary>
    private readonly double[] _rapidPrefix;

    /// <param name="lineSeconds">Seconds of work per line, in program order. Negative entries are read as none.</param>
    public JobTimeEstimate(IEnumerable<double> lineSeconds)
        : this(lineSeconds, [])
    {
    }

    /// <param name="feedSeconds">Seconds of cutting (non-rapid) work per line, in program order.</param>
    /// <param name="rapidSeconds">Seconds of rapid (G0) work per line, in program order.</param>
    public JobTimeEstimate(IEnumerable<double> feedSeconds, IEnumerable<double> rapidSeconds)
    {
        ArgumentNullException.ThrowIfNull(feedSeconds);
        ArgumentNullException.ThrowIfNull(rapidSeconds);

        double[] feed = feedSeconds as double[] ?? feedSeconds.ToArray();
        double[] rapid = rapidSeconds as double[] ?? rapidSeconds.ToArray();
        int count = Math.Max(feed.Length, rapid.Length);

        _feedPrefix = new double[count + 1];
        _rapidPrefix = new double[count + 1];

        for (int i = 0; i < count; i++)
        {
            double f = i < feed.Length && feed[i] > 0d ? feed[i] : 0d;
            double r = i < rapid.Length && rapid[i] > 0d ? rapid[i] : 0d;
            _feedPrefix[i + 1] = _feedPrefix[i] + f;
            _rapidPrefix[i + 1] = _rapidPrefix[i] + r;
        }
    }

    /// <summary>Number of lines the estimate covers.</summary>
    public int LineCount => _feedPrefix.Length - 1;

    /// <summary>Expected run time of cutting moves across the whole program at 100% feed override, in seconds.</summary>
    public double TotalFeedSeconds => _feedPrefix[^1];

    /// <summary>Expected run time of rapid moves across the whole program at 100% rapid override, in seconds.</summary>
    public double TotalRapidSeconds => _rapidPrefix[^1];

    /// <summary>Expected run time of the whole program at 100% overrides, in seconds.</summary>
    public double TotalSeconds => TotalFeedSeconds + TotalRapidSeconds;

    /// <summary>Expected cutting run time of the first <paramref name="completedLines"/> lines, in seconds.</summary>
    public double FeedSecondsBefore(int completedLines) => _feedPrefix[Math.Clamp(completedLines, 0, LineCount)];

    /// <summary>Expected rapid run time of the first <paramref name="completedLines"/> lines, in seconds.</summary>
    public double RapidSecondsBefore(int completedLines) => _rapidPrefix[Math.Clamp(completedLines, 0, LineCount)];

    /// <summary>
    /// Expected run time of the first <paramref name="completedLines"/> lines, in seconds — how much of
    /// the program's work is behind the machine. Counts outside the program are clamped.
    /// </summary>
    public double SecondsBefore(int completedLines) =>
        FeedSecondsBefore(completedLines) + RapidSecondsBefore(completedLines);

    /// <summary>
    /// Expected remaining time after <paramref name="completedLines"/> lines, scaled immediately by the
    /// active feed and rapid override percentages (O(1) using prefix sums).
    /// </summary>
    public double RemainingSeconds(int completedLines, int feedOverridePercent = 100, int rapidOverridePercent = 100)
    {
        double feedScale = feedOverridePercent > 0 ? 100d / feedOverridePercent : 1d;
        double rapidScale = rapidOverridePercent > 0 ? 100d / rapidOverridePercent : 1d;
        double feedLeft = Math.Max(0d, TotalFeedSeconds - FeedSecondsBefore(completedLines));
        double rapidLeft = Math.Max(0d, TotalRapidSeconds - RapidSecondsBefore(completedLines));
        return (feedLeft * feedScale) + (rapidLeft * rapidScale);
    }
}
