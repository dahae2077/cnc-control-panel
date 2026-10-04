/*
 * JobRunner.cs - part of ioSender Core library
 *
 * v0.02 / 2025-09-30 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Grbl;

namespace GrblPilot.Core.Job;

/// <summary>
/// Streams a GCode file to the controller one line at a time, driving the
/// stop-and-wait flow control implemented by <see cref="GCodeStreamer"/>.
/// </summary>
public sealed class JobRunner : IJobRunner
{
    private readonly IGrblProtocol _grbl;
    private readonly GCodeStreamer _streamer;
    private readonly List<string> _lines = new();

    private int _currentLine;
    private CancellationTokenSource? _runCts;
    private Task? _runTask;

    public JobRunner(IGrblProtocol grbl, GCodeStreamer streamer)
    {
        _grbl = grbl;
        _streamer = streamer;
    }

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
    public Task LoadFileAsync(string path, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        string[] lines = File.ReadAllLines(path);
        _lines.Clear();
        _lines.AddRange(lines);
        _currentLine = 0;
        SetState(JobState.Idle);
        FileChanged?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Unload()
    {
        _lines.Clear();
        _currentLine = 0;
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
            // the M6 line. The operator confirms with the tool acknowledgement, and grblHAL then
            // switches to a secondary input buffer; the program only resumes on a cycle start
            // (docs/grbl-protocol.md §8 — the acknowledgement alone does not release the line).
            SetState(JobState.Running);
            await _grbl.ToolAckAsync(ct).ConfigureAwait(false);
            await _grbl.CycleStartAsync(ct).ConfigureAwait(false);
        }
        else if (State == JobState.Paused)
        {
            SetState(JobState.Running);
            await _grbl.CycleStartAsync(ct).ConfigureAwait(false);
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
        await _grbl.FeedHoldAsync(ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken ct = default)
    {
        bool wasActive = State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;

        _runCts?.Cancel();

        // Halt the machine first, then let the run loop unwind.
        if (wasActive)
            await _grbl.SoftResetAsync(ct).ConfigureAwait(false);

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
        _grbl.StatusReportReceived += OnStatusReport;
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
                    .SendAndAwaitAckAsync(_lines[_currentLine], token,
                        () => State is JobState.Paused or JobState.AwaitingToolChange)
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
            // StopAsync or external cancellation.
        }
        finally
        {
            _grbl.StatusReportReceived -= OnStatusReport;
            _streamer.Detach();
            _runCts = null;
            _runTask = null;
        }
    }

    /// <summary>
    /// A manual tool change shows up as the Tool state in the status reports, and the controller
    /// holds back the acknowledgement of the M6 line until it is confirmed. Mirror that in the job
    /// state so the UI can tell the operator what to do and so the acknowledgement wait stays alive
    /// instead of timing out and failing the job.
    /// </summary>
    private void OnStatusReport(object? sender, GrblStateReport report)
    {
        if (report.State == GrblStates.Tool && State == JobState.Running)
            SetState(JobState.AwaitingToolChange);
    }

    private void SetState(JobState newState)
    {
        if (State == newState)
            return;

        State = newState;
        StateChanged?.Invoke(this, newState);
    }
}