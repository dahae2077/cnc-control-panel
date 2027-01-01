/*
 * JobEta.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Job;

/// <summary>The prediction: how much of the program is left, and what that makes the whole run.</summary>
/// <param name="HasEstimate">
/// False while there is nothing to say — too little of the program has run for a rate to mean anything.
/// </param>
public readonly record struct JobEtaSample(bool HasEstimate, TimeSpan Remaining, TimeSpan Total)
{
    /// <summary>No prediction yet.</summary>
    public static JobEtaSample Pending { get; } = new(false, TimeSpan.Zero, TimeSpan.Zero);
}

/// <summary>
/// Turns a program's estimated work (<see cref="JobTimeEstimate"/>) and what has actually happened into
/// a remaining-time prediction.
/// </summary>
/// <remarks>
/// <para>
/// The projection is <c>(work left) × (measured rate)</c>, where the rate comes from the run itself:
/// <c>elapsed ÷ work done</c>. Measuring is what makes the prediction better than extrapolating progress:
/// the model's own errors — a rapid rate that was assumed, acceleration, the acknowledgement round trip —
/// are one factor the measurement absorbs, while what is left of the program is weighted by the same
/// model, so a program ending in a long stretch of rapids does not predict the same as one ending in a
/// long cut.
/// </para>
/// <para>
/// Pure and clock-free by design: the caller hands in the elapsed time and the line count, so every rule
/// here is testable without waiting on a machine.
/// </para>
/// </remarks>
public sealed class JobEta
{
    /// <summary>Work that has to be behind the machine before a rate means anything, in seconds.</summary>
    private const double MinimumWorkSeconds = 3d;

    /// <summary>How long the run has to have taken before a rate means anything, in seconds.</summary>
    /// <remarks>The first acknowledgement and the controller's own start-up are not the program's cost.</remarks>
    private const double MinimumElapsedSeconds = 2d;

    /// <summary>How far a single observation may move the measured rate, as a factor.</summary>
    /// <remarks>
    /// One slow line (a pause the sender did not take the job out of, a stalled link) must not turn into a
    /// prediction of hours.
    /// </remarks>
    public const double RateChangeLimit = 3d;

    /// <summary>Weight a new observation carries in the smoothed rate.</summary>
    private const double ObservationWeight = 0.25d;

    private readonly JobTimeEstimate _estimate;
    private double _rate;               // real seconds per estimated second; 0 until measured
    private double _lastElapsed = -1d;
    private int _lastLines = -1;
    private int _feedOverridePercent = 100;
    private int _rapidOverridePercent = 100;
    private JobEtaSample _sample = JobEtaSample.Pending;

    public JobEta(JobTimeEstimate estimate) =>
        _estimate = estimate ?? throw new ArgumentNullException(nameof(estimate));

    /// <summary>The prediction as of the last <see cref="Update"/>.</summary>
    public JobEtaSample Sample => _sample;

    /// <summary>
    /// Forget what was measured and keep the program's estimate: the same program is about to run again
    /// (rewind), so the observations belong to the previous run.
    /// </summary>
    public void Reset()
    {
        _rate = 0d;
        _lastElapsed = -1d;
        _lastLines = -1;
        _sample = JobEtaSample.Pending;
    }

    /// <summary>
    /// Apply active feed and rapid override percentages immediately to the remaining-time prediction.
    /// </summary>
    public void SetOverrides(int feedOverridePercent, int rapidOverridePercent)
    {
        int feed = feedOverridePercent > 0 ? feedOverridePercent : 100;
        int rapid = rapidOverridePercent > 0 ? rapidOverridePercent : 100;
        if (feed == _feedOverridePercent && rapid == _rapidOverridePercent)
            return;

        _feedOverridePercent = feed;
        _rapidOverridePercent = rapid;

        if (_sample.HasEstimate && _lastLines >= 0 && _lastElapsed >= 0d)
        {
            double remaining = _estimate.RemainingSeconds(_lastLines, _feedOverridePercent, _rapidOverridePercent) * _rate;
            _sample = new JobEtaSample(true,
                TimeSpan.FromSeconds(remaining),
                TimeSpan.FromSeconds(_lastElapsed + remaining));
        }
    }

    /// <summary>
    /// Take in where the run has got to and answer with the prediction that follows from it.
    /// </summary>
    /// <param name="elapsedSeconds">Running time so far, not counting time the job spent held.</param>
    /// <param name="completedLines">Lines the controller has acknowledged.</param>
    public JobEtaSample Update(double elapsedSeconds, int completedLines)
    {
        // Progress and elapsed time are separate bound properties, so the same point can be offered twice
        // (one of them assigned again on its own). A repeated observation must not pull the smoothed rate
        // a second time.
        if (elapsedSeconds == _lastElapsed && completedLines == _lastLines)
            return _sample;

        _lastElapsed = elapsedSeconds;
        _lastLines = completedLines;

        double done = _estimate.SecondsBefore(completedLines);

        // Under the gate the measurement is mostly start-up, and a rate taken from it would be wild. The
        // gate is never more than half the program, so a program that runs in seconds still gets an answer
        // instead of waiting for work that will never come.
        double minimumWork = Math.Min(MinimumWorkSeconds, _estimate.TotalSeconds * 0.5d);
        if (done < minimumWork || elapsedSeconds < MinimumElapsedSeconds)
            return _sample = JobEtaSample.Pending;

        double observed = elapsedSeconds / done;
        _rate = _rate <= 0d
            ? observed
            : _rate + (ObservationWeight *
                       (Math.Clamp(observed, _rate / RateChangeLimit, _rate * RateChangeLimit) - _rate));

        double remaining = _estimate.RemainingSeconds(completedLines, _feedOverridePercent, _rapidOverridePercent) * _rate;

        return _sample = new JobEtaSample(true,
            TimeSpan.FromSeconds(remaining),
            TimeSpan.FromSeconds(elapsedSeconds + remaining));
    }
}
