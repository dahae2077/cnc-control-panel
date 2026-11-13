/*
 * MillingConsoleRun.cs - part of ioSender UI library
 *
 * ⑥ and ⑦: the job traced above the stock, then cut — through the one job runner the app has.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The console's two moves: the air run and the cut, with the gate in front of each and the hold and the
/// stop behind them.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is streamed here either: both programs are handed to <see cref="IJobRunner"/> by
/// <see cref="MillingConsoleMachine"/>, so the sender's flow control, progress and stop are the ones the
/// rest of the app uses. What this class owns is the sequence the console needs — check, load, run, say
/// how it ended — and the one thing that differs between the two: the air run is the program lifted above
/// the stock and the cut is the program itself.
/// </para>
/// <para>
/// The safety context is a delegate rather than a snapshot: the zero, the tool's place and the spindle
/// state are the console's, and the gate has to read them at the moment of the press, not when this was
/// constructed.
/// </para>
/// </remarks>
public sealed class MillingConsoleRun : ObservableObject
{
    private readonly MillingConsoleMachine _machine;
    private readonly IMillingProgramGenerator _generator;
    private readonly IMillingNarrator _narrator;
    private readonly double _airRunHeight;
    private readonly Func<MillingSafetyContext> _context;

    /// <summary>The program in flight, for the progress line.</summary>
    private MillingProgram? _program;

    /// <summary>Whether the operator stopped the run; the run's own ending must not overwrite that.</summary>
    private bool _stopped;

    /// <summary>Which of the two moves is in flight.</summary>
    private MillingSafetyPhase _phase = MillingSafetyPhase.AirRun;

    /// <summary>Builds the two moves on the machine, the CAM and the words.</summary>
    /// <param name="machine">The console's door to the machine.</param>
    /// <param name="generator">The CAM the job's own program comes from.</param>
    /// <param name="narrator">The sentences a refusal is said with.</param>
    /// <param name="airRunHeight">How far above the stock the air run is made, in millimetres.</param>
    /// <param name="context">The setup and machine state the safety checks read, at the press.</param>
    public MillingConsoleRun(MillingConsoleMachine machine, IMillingProgramGenerator generator,
                             IMillingNarrator narrator, double airRunHeight,
                             Func<MillingSafetyContext> context)
    {
        _machine = machine ?? throw new ArgumentNullException(nameof(machine));
        _generator = generator ?? throw new ArgumentNullException(nameof(generator));
        _narrator = narrator ?? throw new ArgumentNullException(nameof(narrator));
        _airRunHeight = Math.Max(0, airRunHeight);
        _context = context ?? throw new ArgumentNullException(nameof(context));

        _machine.LineCompleted += (_, _) => Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised with a line the console should say (what started, how it ended, why it was refused).</summary>
    public event EventHandler<string>? Said;

    /// <summary>Raised once when a run ends, with what to ask next.</summary>
    public event EventHandler<MillingRunOutcome>? Finished;

    /// <summary>Raised when the state or the progress changed — possibly off the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>What the machine is doing: running, held, ended, or refused.</summary>
    public MillingConsoleState State { get; private set; } = MillingConsoleState.Waiting;

    /// <summary>The run in flight, for a scenario that waits for the machine to finish.</summary>
    public Task? Active { get; private set; }

    /// <summary>Whether the sender is in the middle of a program.</summary>
    public bool IsRunning => _machine.IsRunning;

    /// <summary>The cut's progress, or the air run's, in one line.</summary>
    public string Progress
    {
        get
        {
            if (_program is null)
                return string.Empty;

            int total = _machine.TotalLines;
            int line = _machine.CurrentLine;

            if (_phase == MillingSafetyPhase.AirRun)
                return MillingConsoleSpeech.AirRunProgress(line, total);

            double fraction = total > 0 ? Math.Clamp((double)line / total, 0, 1) : 0;
            int passes = Math.Max(1, _program.Passes);
            int pass = Math.Clamp((int)Math.Ceiling(fraction * passes), 1, passes);
            int minutes = Math.Max(0, (int)Math.Ceiling(_program.EstimatedTime.TotalMinutes * (1 - fraction)));

            return MillingConsoleSpeech.CutProgress(pass, passes, _machine.Current.Z, minutes);
        }
    }

    /// <summary>
    /// Traces the job above the stock: gate first, then the lifted program, then the run.
    /// </summary>
    /// <param name="job">The job whose paths are traced.</param>
    /// <returns>Whether the run was started; a refusal has been said.</returns>
    public bool TryStartAirRun(MillingJob job)
    {
        if (!Gate(MillingSafetyPhase.AirRun))
            return false;

        MillingProgram program = MillingAirRun.Program(job, _generator, _airRunHeight);

        if (!program.IsValid)
        {
            Say(MillingConsoleSpeech.NoProgram);
            return false;
        }

        _phase = MillingSafetyPhase.AirRun;
        _stopped = false;
        _program = program;
        SetState(MillingConsoleState.AirRun);
        Say(MillingConsoleSpeech.AirRunParked);
        Active = RunAirRunAsync(job, program);
        return true;
    }

    /// <summary>Cuts the job: gate first, then the job's own program, then the run.</summary>
    /// <param name="job">The job to cut.</param>
    /// <param name="name">The name the program is loaded under, for the job bar.</param>
    /// <returns>Whether the run was started; a refusal has been said.</returns>
    public bool TryStartCut(MillingJob job, string name)
    {
        if (!Gate(MillingSafetyPhase.Cut))
            return false;

        MillingProgram program = _generator.Generate(job);

        if (!program.IsValid)
        {
            Say(MillingConsoleSpeech.NoProgram);
            return false;
        }

        _phase = MillingSafetyPhase.Cut;
        _stopped = false;
        _program = program;
        SetState(MillingConsoleState.Cutting);
        Say(MillingConsoleSpeech.Cutting);
        Active = RunCutAsync(program, name);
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
            SetState(MillingConsoleState.Paused);
            Say(MillingConsoleSpeech.Paused);
        }
    }

    /// <summary>
    /// Carries on from a hold. The run's own task is already awaited by whoever started it, so carrying on
    /// must not wait for the program to finish — a button that did would hold for minutes.
    /// </summary>
    public Task ResumeAsync(CancellationToken ct = default)
    {
        SetState(_phase == MillingSafetyPhase.AirRun ? MillingConsoleState.AirRun : MillingConsoleState.Cutting);
        Say(MillingConsoleSpeech.Resumed);
        _ = ResumeInBackgroundAsync(ct);
        return Task.CompletedTask;
    }

    /// <summary>Stops the run where it stands and says how it ended.</summary>
    public async Task StopAsync(CancellationToken ct = default)
    {
        _stopped = true;

        try
        {
            await _machine.StopAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            Say(ex.Message);
        }

        SetState(MillingConsoleState.Waiting);
        Say(MillingConsoleSpeech.Stopped);
        Finished?.Invoke(this, _phase == MillingSafetyPhase.AirRun
            ? MillingRunOutcome.AirRunStopped
            : MillingRunOutcome.CutStopped);
    }

    /// <summary>Forgets a refusal, so the band goes back to waiting on the operator.</summary>
    public void ClearError()
    {
        if (State == MillingConsoleState.Error)
            SetState(MillingConsoleState.Waiting);
    }

    // ── The runs ────────────────────────────────────────

    private async Task RunAirRunAsync(MillingJob job, MillingProgram program)
    {
        await RunAsync(program, ProgramName("헛돌리기")).ConfigureAwait(false);

        if (_stopped)
            return;

        if (_machine.State == JobState.Completed)
        {
            SetState(MillingConsoleState.Waiting);
            Say(MillingConsoleSpeech.AirRunDone);
            Finished?.Invoke(this, MillingRunOutcome.AirRunDone);
            return;
        }

        SetState(MillingConsoleState.Error);
        Say(MillingConsoleSpeech.AirRunFailed);
        Finished?.Invoke(this, MillingRunOutcome.AirRunFailed);
    }

    private async Task RunCutAsync(MillingProgram program, string name)
    {
        await RunAsync(program, name).ConfigureAwait(false);

        if (_stopped)
            return;

        if (_machine.State != JobState.Completed)
        {
            SetState(MillingConsoleState.Error);
            Say(MillingConsoleSpeech.CutFailed);
            Finished?.Invoke(this, MillingRunOutcome.CutFailed);
            return;
        }

        // Off the work before saying so: the operator reaches for the part, not for a turning cutter.
        try
        {
            await _machine.JogAsync('Z', 10).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Say(ex.Message);
        }

        SetState(MillingConsoleState.Waiting);
        Say(MillingConsoleSpeech.CutDone);
        Finished?.Invoke(this, MillingRunOutcome.CutDone);
    }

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

    /// <summary>Runs the checks for a phase and says the refusals. False means no program was loaded.</summary>
    private bool Gate(MillingSafetyPhase phase)
    {
        MillingSafetyReport report = MillingSafety.Evaluate(_context(), phase);

        if (report.CanStart)
            return true;

        SetState(MillingConsoleState.Error);

        foreach (MillingSafetyIssue issue in report.Blocking.Take(3))
            Say(_narrator.Explain(issue));

        return false;
    }

    private void SetState(MillingConsoleState state)
    {
        State = state;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Say(string text) => Said?.Invoke(this, text);

    /// <summary>The loaded program's name, so the job bar says what the console sent.</summary>
    private static string ProgramName(string what) => $"밀링 콘솔 · {what}";
}
