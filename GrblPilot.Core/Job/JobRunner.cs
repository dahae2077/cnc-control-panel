/*
 * JobRunner.cs - part of ioSender Core library
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Job;

/// <summary>
/// Streams a GCode file to the controller one line at a time, driving the
/// stop-and-wait flow control implemented by <see cref="GCodeStreamer"/>.
/// </summary>
public sealed class JobRunner : IJobRunner
{
    private readonly IControllerProtocol _controller;
    private readonly GCodeStreamer _streamer;
    private readonly List<string> _lines = new();

    /// <summary>
    /// Optional: a controller that stops answering (cable out, crash, reset) must not leave the run
    /// waiting for ever, so the watchdog is what ends it — and what tells the UI how long the link
    /// has been quiet.
    /// </summary>
    private readonly ILinkWatchdog? _watchdog;

    private int _currentLine;
    private CancellationTokenSource? _runCts;
    private Task? _runTask;

    /// <summary>
    /// State to park the runner in when the controller cut the run short, or null while the run is
    /// the app's own. Set from the receive thread (see <see cref="OnAlarm"/>).
    /// </summary>
    private JobState? _abortState;

    /// <summary>
    /// The last status report, so a late acknowledgement can be read against what the machine is
    /// doing (see <see cref="KeepWaitingWhenLate"/>).
    /// </summary>
    private ControllerState? _lastReport;

    public JobRunner(IControllerProtocol controller, GCodeStreamer streamer, ILinkWatchdog? watchdog = null)
    {
        _controller = controller;
        _streamer = streamer;
        _watchdog = watchdog;

        if (_watchdog is not null)
        {
            _watchdog.SilenceChanged += OnSilenceChanged;
            _watchdog.LinkLost += OnLinkLost;
        }
    }

    /// <inheritdoc />
    public event EventHandler<int>? ControllerSilence;

    /// <inheritdoc />
    public JobState State { get; private set; } = JobState.Idle;

    /// <inheritdoc />
    public int CurrentLine => _currentLine;

    /// <inheritdoc />
    public int TotalLines => _lines.Count;

    /// <inheritdoc />
    public IReadOnlyList<string> Lines => _lines;

    /// <inheritdoc />
    public event EventHandler<JobState>? StateChanged;

    /// <inheritdoc />
    public event EventHandler<int>? LineCompleted;

    /// <inheritdoc />
    public event EventHandler? FileChanged;

    // ── Loading ─────────────────────────────────────────

    /// <inheritdoc />
    public string? ProgramName { get; private set; }

    /// <inheritdoc />
    public Task LoadFileAsync(string path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        Load(File.ReadAllLines(path), path);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void LoadProgram(IReadOnlyList<string> lines, string name) => Load(lines, name);

    /// <inheritdoc />
    public void Unload()
    {
        _lines.Clear();
        _currentLine = 0;
        ProgramName = null;
        SetState(JobState.Idle);
        FileChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The one place a program goes into the runner, whoever produced it.</summary>
    private void Load(IReadOnlyList<string> lines, string name)
    {
        _lines.Clear();
        _lines.AddRange(lines);
        _currentLine = 0;
        ProgramName = name;
        SetState(JobState.Idle);
        FileChanged?.Invoke(this, EventArgs.Empty);
    }

    // ── Execution ───────────────────────────────────────

    /// <inheritdoc />
    public Task StartAsync(CancellationToken ct = default) => StartAsync(1, ct);

    /// <inheritdoc />
    public Task StartAsync(int fromLine, CancellationToken ct = default)
    {
        // A job that is running, feed-held, or parked on a tool change is not started again —
        // only resumed (see ResumeAsync).
        if (State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange)
            return Task.CompletedTask;

        _currentLine = Math.Clamp(fromLine - 1, 0, _lines.Count);
        SetState(JobState.Running);
        _runTask = RunAsync(ct);
        return _runTask;
    }

    /// <inheritdoc />
    public async Task ResumeAsync(CancellationToken ct = default)
    {
        if (State == JobState.AwaitingToolChange)
        {
            // The controller parked on a manual tool change and is holding the acknowledgement of
            // the M6 line. The operator confirms with the tool acknowledgement, and the controller
            // then switches to a secondary input buffer; the program only resumes on a cycle start
            // (agent/specs/grbl-protocol.md §8 — the acknowledgement alone does not release the line).
            SetState(JobState.Running);
            await _controller.ToolAckAsync(ct).ConfigureAwait(false);
            await _controller.CycleStartAsync(ct).ConfigureAwait(false);
        }
        else if (State == JobState.Paused)
        {
            SetState(JobState.Running);
            await _controller.CycleStartAsync(ct).ConfigureAwait(false);
        }
        else
        {
            return;
        }

        // Release the parked loop and let it continue. Never start a second loop - that would
        // stream every remaining line twice.
        Task? run = _runTask;
        if (run is not null)
            await run.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task PauseAsync(CancellationToken ct = default)
    {
        if (State != JobState.Running)
            return;

        SetState(JobState.Paused);
        await _controller.FeedHoldAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken ct = default)
    {
        bool wasActive = State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

        _runCts?.Cancel();

        // Halt the machine first, then let the run loop unwind.
        if (wasActive)
            await _controller.SoftResetAsync(ct).ConfigureAwait(false);

        Task? run = _runTask;
        if (run is not null)
        {
            try
            {
                await run.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Expected when the loop is aborted.
            }
        }

        _currentLine = 0;
        SetState(JobState.Idle);
    }

    // ── Run loop ────────────────────────────────────────

    private async Task RunAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _runCts = cts;
        CancellationToken token = cts.Token;

        _streamer.Attach();
        _controller.StateChanged += OnStatusReport;
        _controller.AlarmReceived += OnAlarm;
        _controller.ResetReceived += OnReset;
        _abortState = null;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();

                if (_currentLine >= _lines.Count)
                {
                    SetState(JobState.Completed);
                    return;
                }

                // Honour a feed hold before sending anything new. A pending tool change parks here
                // too: the controller answers the M6 line only after the operator confirms it.
                while (State is JobState.Paused or JobState.AwaitingToolChange)
                    await Task.Delay(50, token).ConfigureAwait(false);

                var ack = await _streamer
                    .SendAndAwaitAckAsync(_lines[_currentLine], token, KeepWaitingWhenLate)
                    .ConfigureAwait(false);

                if (ack != GCodeStreamer.LineAck.Acknowledged)
                {
                    SetState(JobState.Error);
                    return;
                }

                _currentLine++;
                LineCompleted?.Invoke(this, _currentLine);
            }
        }
        catch (OperationCanceledException)
        {
            // StopAsync cancels too, and parks the runner in Idle once the run has unwound. An
            // abort is different: the controller alarmed or reset, so the program did not finish
            // under its own steam and the runner has to say how it ended.
            if (_abortState is { } aborted)
                SetState(aborted);
        }
        finally
        {
            _controller.StateChanged -= OnStatusReport;
            _controller.AlarmReceived -= OnAlarm;
            _controller.ResetReceived -= OnReset;
            _streamer.Detach();
            _runCts = null;
            _runTask = null;
        }
    }

    /// <summary>
    /// The controller alarmed: it will not acknowledge the line it is holding, and none of the
    /// program that follows can run. Ending the run here is what keeps the operator from watching a
    /// job that still looks active for the whole acknowledgement timeout (30 s).
    /// </summary>
    private void OnAlarm(object? sender, int code) => Abort(JobState.Error);

    /// <summary>
    /// The controller reset: the program is gone, so the run stops. Without this the sender kept
    /// streaming into a controller that would never acknowledge anything again.
    /// </summary>
    private void OnReset(object? sender, EventArgs e) => Abort(JobState.Idle);

    /// <summary>Cut the run short because the controller ended the program.</summary>
    private void Abort(JobState state)
    {
        if (State is not (JobState.Running or JobState.Paused or JobState.AwaitingToolChange))
            return;

        _abortState = state;
        _runCts?.Cancel();
    }

    /// <summary>
    /// A manual tool change shows up as the Tool state in the status reports, and the controller
    /// holds back the acknowledgement of the M6 line until it is confirmed. Mirror that in the job
    /// state so the UI can tell the operator what to do and so the acknowledgement wait stays alive
    /// instead of timing out and failing the job.
    /// </summary>
    /// <remarks>
    /// The controller stops for other reasons too (a feed hold, the safety door), and each one means
    /// the same thing to the sender: it is holding the acknowledgements until it is told to carry on,
    /// so the job is not running any more and waiting for an acknowledgement is not a failure.
    /// The questions are asked of the neutral state, not of a protocol's own enum.
    /// </remarks>
    private void OnStatusReport(object? sender, ControllerState report)
    {
        _lastReport = report;

        // The app may have missed the ALARM line (it reconnected into an alarm, say), but the
        // report says the same thing: nothing sent now will ever be acknowledged.
        if (report.IsAlarmed)
        {
            Abort(JobState.Error);
            return;
        }

        if (State != JobState.Running)
            return;

        if (report.IsToolChangePending)
            SetState(JobState.AwaitingToolChange);
        else if (report.IsMotionHeld)
            SetState(JobState.Paused);
    }

    /// <summary>
    /// Whether a missing acknowledgement is worth waiting for instead of failing the job.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A hold or a manual tool change withholds the acknowledgement until cycle start, and so does a
    /// line that is still standing in the controller's planner queue: <c>ok</c> means "taken into the
    /// queue", not "done", so the last block's acknowledgement arrives when the machine reaches it. A
    /// program small enough to be buffered whole therefore waits exactly as long as it runs — on the
    /// real machine a 47-line air run was buffered into a 100-block planner at once and its final
    /// <c>M30</c> was answered 95 s later, well past the 30 s timeout, failing a run that had gone
    /// perfectly (2026-11-14).
    /// </para>
    /// <para>
    /// Waiting is safe because it cannot become "wait for ever": a controller that stops answering
    /// altogether is what <see cref="Communication.ILinkWatchdog"/> ends the run on.
    /// </para>
    /// </remarks>
    private bool KeepWaitingWhenLate() =>
        State is JobState.Paused or JobState.AwaitingToolChange
        || _lastReport?.State == ControllerStatus.Run;

    private void SetState(JobState newState)
    {
        if (State == newState)
            return;

        State = newState;
        StateChanged?.Invoke(this, newState);

        // Silence only means something while the sender is waiting on a program. A held controller
        // keeps reporting status, so a feed hold never shows up here as a lost link.
        if (IsActive(newState))
            _watchdog?.Start();
        else
            _watchdog?.Stop();
    }

    private static bool IsActive(JobState state) =>
        state is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

    /// <summary>
    /// The link has been quiet long enough to give up: end the run instead of waiting for ever.
    /// Nothing is sent to the controller — a link that is not talking is not taking commands
    /// either, and a soft reset here would only lose the operator's position.
    /// </summary>
    private void OnLinkLost(object? sender, EventArgs e) => Abort(JobState.Error);

    private void OnSilenceChanged(object? sender, int seconds) => ControllerSilence?.Invoke(this, seconds);
}
