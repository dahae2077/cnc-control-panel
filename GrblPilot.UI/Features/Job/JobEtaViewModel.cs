/*
 * JobEtaViewModel.cs - part of ioSender UI library
 *
 * The job's run time as the operator reads it: the estimate for the loaded program, and how much of it
 * is left.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Job;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Job;

/// <summary>
/// The job's run time as the operator reads it: how long the loaded program should take, and how much of
/// it is left.
/// </summary>
/// <remarks>
/// <para>
/// Owned by <see cref="JobViewModel"/>, which supplies the two things this cannot know by itself: what the
/// program is (when one is loaded) and where the run has got to (elapsed time and lines completed). The
/// arithmetic lives in Core (<see cref="JobEta"/>), so what is here is state and nothing else.
/// </para>
/// <para>
/// A program's estimate is built off the UI thread: estimating walks every line of it, and a real program
/// runs to tens of thousands of lines.
/// </para>
/// </remarks>
public partial class JobEtaViewModel : ObservableObject
{
    private readonly IProgramTimeEstimator? _estimator;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILocalizationService? _localization;

    private JobEta? _eta;
    private JobTimeEstimate? _estimate;
    private bool _isEstimating;
    private int _previewLine;
    private int _feedOverridePercent = 100;
    private int _rapidOverridePercent = 100;

    /// <summary>Which load the running estimate belongs to, so a slow one cannot overwrite a newer one.</summary>
    private int _generation;

    public JobEtaViewModel(IProgramTimeEstimator? estimator = null, IUiDispatcher? dispatcher = null,
                           ILocalizationService? localization = null)
    {
        _estimator = estimator;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();
        _localization = localization;
    }

    /// <summary>
    /// Expected run time of the whole program: the estimate made when it was loaded, refreshed with what
    /// the run itself measures.
    /// </summary>
    [ObservableProperty]
    private TimeSpan _estimatedTotalTime;

    /// <summary>True when there is a total to show (see <see cref="EstimatedTotalTime"/>).</summary>
    [ObservableProperty]
    private bool _hasEstimatedTotalTime;

    /// <summary>How much of the program is expected to be left.</summary>
    [ObservableProperty]
    private TimeSpan _remainingTime;

    /// <summary>True once <see cref="RemainingTime"/> means something (see <see cref="JobEta"/>'s gate).</summary>
    [ObservableProperty]
    private bool _hasRemainingTime;

    /// <summary>
    /// True while a job is in flight — running, feed-held or parked on a tool change. Outside that the
    /// read-out means nothing, so it stays quiet.
    /// </summary>
    [ObservableProperty]
    private bool _isActive;

    /// <summary>True while the read-out has something to say at all: a job in flight and a program it knows.</summary>
    public bool IsShowing => IsActive && _eta is not null;

    /// <summary>
    /// A job is in flight and there is not enough of it behind the machine to predict the rest: the read-out
    /// says so rather than showing a number nobody can stand behind.
    /// </summary>
    public bool IsPending => IsShowing && !HasRemainingTime;

    /// <summary>
    /// The job bar's remaining-time read-out: shows the pre-calculated estimate as soon as the program is
    /// loaded (updating from the seek slider position while idle), and switches to the measured prediction
    /// once the run has gathered enough data.
    /// </summary>
    public string RemainingText
    {
        get
        {
            if (IsShowing && HasRemainingTime)
            {
                return string.Format(
                    Localized("Job_RemainingTimeFormat", "Left {0}"),
                    RemainingTime.ToString(@"hh\:mm\:ss"));
            }

            if (HasEstimatedTotalTime && _estimate is not null)
            {
                double seconds = _estimate.RemainingSeconds(_previewLine, _feedOverridePercent, _rapidOverridePercent);
                return string.Format(
                    Localized("Job_RemainingTimeFormat", "Left {0}"),
                    TimeSpan.FromSeconds(seconds).ToString(@"hh\:mm\:ss"));
            }

            if (IsShowing || _isEstimating)
            {
                return string.Format(
                    Localized("Job_RemainingTimeFormat", "Left {0}"),
                    Localized("Job_EtaPending", "working it out…"));
            }

            return string.Empty;
        }
    }

    /// <summary>
    /// Apply active feed and rapid override percentages (O(1), no re-parsing required) so the remaining
    /// time reflects override adjustments immediately both before and during a run.
    /// </summary>
    public void SetOverrides(int feedOverridePercent, int rapidOverridePercent)
    {
        int feed = feedOverridePercent > 0 ? feedOverridePercent : 100;
        int rapid = rapidOverridePercent > 0 ? rapidOverridePercent : 100;
        if (feed == _feedOverridePercent && rapid == _rapidOverridePercent)
            return;

        _feedOverridePercent = feed;
        _rapidOverridePercent = rapid;
        _eta?.SetOverrides(feed, rapid);

        if (IsActive && _eta is { Sample.HasEstimate: true })
        {
            RemainingTime = _eta.Sample.Remaining;
            EstimatedTotalTime = _eta.Sample.Total;
            HasEstimatedTotalTime = true;
        }
        else if (!IsActive && HasEstimatedTotalTime && _estimate is not null)
        {
            EstimatedTotalTime = TimeSpan.FromSeconds(_estimate.RemainingSeconds(0, _feedOverridePercent, _rapidOverridePercent));
        }

        NotifyReadout();
    }

    /// <summary>
    /// Update the preview start line while the job is not running so the pre-calculated remaining time
    /// tracks the seek slider or selected NC line immediately.
    /// </summary>
    public void SetPreviewLine(int line)
    {
        if (_previewLine == line)
            return;

        _previewLine = line;
        if (!IsActive && HasEstimatedTotalTime)
            OnPropertyChanged(nameof(RemainingText));
    }

    /// <summary>
    /// A program was loaded — or unloaded, which arrives here as an empty one: estimate it and start over.
    /// </summary>
    public void Begin(IReadOnlyList<string> lines)
    {
        int generation = ++_generation;

        _eta = null;
        _estimate = null;
        _previewLine = 0;
        RemainingTime = TimeSpan.Zero;
        HasRemainingTime = false;

        if (_estimator is null || lines is null || lines.Count == 0)
        {
            _isEstimating = false;
            EstimatedTotalTime = TimeSpan.Zero;
            HasEstimatedTotalTime = false;
            NotifyReadout();
            return;
        }

        _isEstimating = true;
        string[] program = [.. lines];
        NotifyReadout();
        _ = EstimateAsync(generation, program);
    }

    /// <summary>
    /// Where the run has got to: the prediction follows from it. Called where progress changes, so the
    /// read-out is derived from the same state as the progress bar instead of running on a clock of its own.
    /// </summary>
    public void Update(TimeSpan elapsed, int completedLines)
    {
        if (_eta is null || !IsActive)
            return;

        JobEtaSample sample = _eta.Update(elapsed.TotalSeconds, completedLines);

        HasRemainingTime = sample.HasEstimate;
        RemainingTime = sample.Remaining;

        if (sample.HasEstimate)
        {
            EstimatedTotalTime = sample.Total;
            HasEstimatedTotalTime = true;
        }
    }

    /// <summary>
    /// The same program is about to run from the start: keep its estimate, drop what the previous run
    /// measured, so the read-out goes back to "no prediction" instead of projecting a stale rate.
    /// </summary>
    public void Restart()
    {
        _eta?.Reset();
        RemainingTime = TimeSpan.Zero;
        HasRemainingTime = false;
    }

    /// <summary>Nothing is loaded any more.</summary>
    public void Clear()
    {
        _generation++;
        _eta = null;
        _estimate = null;
        _isEstimating = false;
        _previewLine = 0;
        EstimatedTotalTime = TimeSpan.Zero;
        HasEstimatedTotalTime = false;
        RemainingTime = TimeSpan.Zero;
        HasRemainingTime = false;
        NotifyReadout();
    }

    /// <summary>
    /// Estimate the loaded program — off the UI thread, so a large program does not stall the window that is
    /// showing it.
    /// </summary>
    private async Task EstimateAsync(int generation, string[] program)
    {
        JobTimeEstimate estimate = await Task.Run(() => _estimator!.Estimate(program)).ConfigureAwait(false);

        _dispatcher.Post(() =>
        {
            // A different program has been loaded while this one was being estimated: its numbers belong to a
            // program that is no longer in the job.
            if (generation != _generation)
                return;

            // A program this model finds no work in — comments, dwells, a bare list of commands — still gets a
            // prediction: every line weighs the same, which is what a plain progress percentage says.
            JobTimeEstimate weighted = estimate.TotalSeconds > 0d
                ? estimate
                : JobTimeEstimate.Uniform(estimate.LineCount);

            _isEstimating = false;
            _estimate = estimate.TotalSeconds > 0d ? estimate : null;
            _eta = new JobEta(weighted);
            _eta.SetOverrides(_feedOverridePercent, _rapidOverridePercent);

            // Only a modelled program has a total worth showing before the run: the fallback's "seconds" are
            // line counts, which would read as a run time and are not one.
            EstimatedTotalTime = TimeSpan.FromSeconds(
                estimate.TotalSeconds > 0d
                    ? estimate.RemainingSeconds(0, _feedOverridePercent, _rapidOverridePercent)
                    : 0d);
            HasEstimatedTotalTime = estimate.TotalSeconds > 0d;

            NotifyReadout();
        });
    }

    /// <summary>The read-out is derived from the properties above, so a change in any of them notifies it.</summary>
    private void NotifyReadout()
    {
        OnPropertyChanged(nameof(IsShowing));
        OnPropertyChanged(nameof(IsPending));
        OnPropertyChanged(nameof(RemainingText));
    }

    /// <summary>
    /// A job that is no longer in flight has no prediction, so it is dropped rather than left behind: a
    /// stale "what is left" reads as a job that is still running (measured — an assertion that waited on
    /// <see cref="HasRemainingTime"/> passed while the read-out had already gone from the screen).
    /// </summary>
    partial void OnIsActiveChanged(bool value)
    {
        if (!value)
            Restart();

        NotifyReadout();
    }

    partial void OnHasRemainingTimeChanged(bool value) => NotifyReadout();

    partial void OnRemainingTimeChanged(TimeSpan value) => NotifyReadout();

    private string Localized(string key, string fallback) =>
        _localization?.GetString(key, fallback) ?? fallback;
}
