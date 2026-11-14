/*
 * MillingRun.cs - part of ioSender UI library
 *
 * The air run: the job checked, lifted above the stock, and traced through the one job runner the app has.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The screen's one move before the cut: the job run ten millimetres above the stock, with the gate in
/// front of it and the hold and the stop behind it.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is streamed here: the lifted program is handed to <see cref="IJobRunner"/> by
/// <see cref="MillingMachine"/>, so the sender's flow control, progress and stop are the ones the rest of
/// the app uses. What this class owns is the sequence the screen needs — check, lift, load, run, say how
/// it ended.
/// </para>
/// <para>
/// The safety context is a delegate rather than a snapshot: the zero, the tool's place and the job are the
/// screen's, and the gate has to read them at the moment of the press, not when this was constructed.
/// </para>
/// </remarks>
public sealed class MillingRun : ObservableObject
{
    private readonly MillingMachine _machine;
    private readonly IMillingProgramGenerator _generator;
    private readonly IMillingNarrator _narrator;
    private readonly double _airRunHeight;
    private readonly Func<MillingSafetyContext> _context;

    /// <summary>The lifted program in flight, for the progress line.</summary>
    private MillingProgram? _program;

    /// <summary>Whether the operator stopped the run; the run's own ending must not overwrite that.</summary>
    private bool _stopped;

    /// <summary>Builds the run on the machine, the CAM and the words.</summary>
    /// <param name="machine">The screen's door to the machine.</param>
    /// <param name="generator">The CAM the job's own program comes from.</param>
    /// <param name="narrator">The sentences a refusal is said with.</param>
    /// <param name="airRunHeight">How far above the stock the run is made, in millimetres.</param>
    /// <param name="context">The setup and machine state the safety checks read, at the press.</param>
    public MillingRun(MillingMachine machine, IMillingProgramGenerator generator, IMillingNarrator narrator,
                      double airRunHeight, Func<MillingSafetyContext> context)
    {
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _narrator = narrator ?? throw new ArgumentNullException(nameof(narrator));
        _airRunHeight = Math.Max(0, airRunHeight);
        _context = context ?? throw new ArgumentNullException(nameof(context));

        _machine.LineCompleted += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised with a line the screen should say (what started, how it ended, why it was refused).</summary>
    public event EventHandler<string>? Said;

    /// <summary>Raised when the state or the progress changed — possibly off the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised once when a run ends; the screen decides what a finished trace means to it.</summary>
    public event EventHandler? Finished;

    /// <summary>What the machine is doing: waiting, tracing, held, or refused.</summary>
    public MillingRunState State { get; private set; } = MillingRunState.Waiting;

    /// <summary>The run in flight, for a scenario that waits for the machine to finish.</summary>
    public Task? Active { get; private set; }

    /// <summary>Whether the sender is in the middle of a program.</summary>
    public bool IsRunning => _machine.IsRunning;

    /// <summary>How far above the stock the run is made, in millimetres.</summary>
    public double AirRunHeight => _airRunHeight;

    /// <summary>The run's progress, in the lifted program's own lines.</summary>
    public string Progress
    {
        get
        {
            if (_program is null)
                return string.Empty;

            return MillingSpeech.AirRunProgress(_machine.CurrentLine, _machine.TotalLines);
        }
    }

    /// <summary>Whether the machine finished the last run — the screen's "공중 주행 끝".</summary>
    public bool LastRunCompleted => _machine.State == JobState.Completed;

    /// <summary>The checks for a phase, as they stand at this moment.</summary>
    /// <param name="phase">Whether the coming move is the air run or the cut.</param>
    public MillingSafetyReport Check(MillingSafetyPhase phase) => MillingSafety.Evaluate(_context(), phase);

    /// <summary>The findings for a phase, in the operator's words; nothing when the move may go ahead.</summary>
    /// <param name="phase">Whether the coming move is the air run or the cut.</param>
    public IReadOnlyList<string> Explain(MillingSafetyPhase phase) =>
        Check(phase).Issues.Select(_narrator.Explain).ToList();

    /// <summary>Whether the job may be traced now: the gate is clear and nothing is running.</summary>
    /// <param name="job">The job about to be traced.</param>
    public bool CanStartAirRun(MillingJob job) =>
        !IsRunning && job.Operations.Count > 0 && Check(MillingSafetyPhase.AirRun).CanStart;

    /// <summary>
    /// Traces the job above the stock: gate first, then the lifted program, then the run.
    /// </summary>
    /// <param name="job">The job whose paths are traced.</param>
    /// <param name="name">The name the program is loaded under, for the job bar.</param>
    /// <returns>Whether the run was started; a refusal has been said.</returns>
    public bool TryStartAirRun(MillingJob job, string name)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (IsRunning || !Gate(MillingSafetyPhase.AirRun))
            return false;

        MillingProgram program = MillingAirRun.Program(job, _generator, _airRunHeight);

        if (!program.IsValid)
        {
            SetState(MillingRunState.Error);
            Say(MillingSpeech.NoProgram);
            return false;
        }

        _stopped = false;
        _program = program;
        SetState(MillingRunState.AirRun);
        Say(MillingSpeech.AirRunParked);
        Active = RunAsync(program, name);
        return true;
    }

    /// <summary>Holds the feed where the machine stands.</summary>
    public async Task PauseAsync(CancellationToken ct = default)
    {
        try
        {
            await _machine.PauseAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Say(ex.Message);
            return;
        }

        if (_machine.State == JobState.Paused)
        {
            SetState(MillingRunState.Paused);
            Say(MillingSpeech.Paused);
        }
    }

    /// <summary>
    /// Carries on from a hold. The run's own task is already awaited by whoever started it, so carrying on
    /// must not wait for the program to finish — a button that did would hold for minutes.
    /// </summary>
    public Task ResumeAsync(CancellationToken ct = default)
    {
        SetState(MillingRunState.AirRun);
        Say(MillingSpeech.Resumed);
        _ = ResumeInBackgroundAsync(ct);
        return Task.CompletedTask;
    }

    /// <summary>Stops the run where it stands and says how it ended.</summary>
    public async Task StopAsync(CancellationToken ct = default)
    {
        if (!IsRunning)
        {
            Say(MillingSpeech.NotRunning);
            return;
        }

        _stopped = true;

        try
        {
            await _machine.StopAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Say(ex.Message);
        }

        SetState(MillingRunState.Waiting);
        Say(MillingSpeech.Stopped);
        Finished?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Forgets a refusal, so the state goes back to waiting on the operator.</summary>
    public void ClearError()
    {
        if (State == MillingRunState.Error)
            SetState(MillingRunState.Waiting);
    }

    // ── The run ─────────────────────────────────────────

    private async Task RunAsync(MillingProgram program, string name)
    {
        try
        {
            await _machine.RunAsync(program.Lines, name).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Say(ex.Message);
        }

        if (_stopped)
            return;

        if (_machine.State == JobState.Completed)
        {
            SetState(MillingRunState.Waiting);
            Say(MillingSpeech.AirRunDone);
        }
        else
        {
            SetState(MillingRunState.Error);
            Say(MillingSpeech.AirRunFailed);
        }

        Finished?.Invoke(this, EventArgs.Empty);
    }

    private async Task ResumeInBackgroundAsync(CancellationToken ct)
    {
        try
        {
            await _machine.ResumeAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Say(ex.Message);
        }
    }

    // ── The gate ────────────────────────────────────────

    /// <summary>Runs the checks for a phase and says the refusals. False means nothing was sent.</summary>
    private bool Gate(MillingSafetyPhase phase)
    {
        MillingSafetyReport report = Check(phase);

        if (report.CanStart)
            return true;

        SetState(MillingRunState.Error);

        foreach (MillingSafetyIssue issue in report.Blocking.Take(3))
            Say(_narrator.Explain(issue));

        return false;
    }

    private void SetState(MillingRunState state)
    {
        State = state;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Say(string text) => Said?.Invoke(this, text);
}
