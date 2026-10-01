/*
 * JobRunner.cs - part of ioSender Core library
 *
 * v0.02 / 2025-09-30 / Io Engineering (Terje Io)
 */

using ioSender.Core.Grbl;

namespace ioSender.Core.Job;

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
        if (State is JobState.Running or JobState.Paused)
            return Task.CompletedTask;

        _currentLine = Math.Clamp(fromLine - 1, 0, _lines.Count);
        SetState(JobState.Running);
        _runTask = RunAsync(ct);
        return _runTask;
    }

    /// <inheritdoc />
    public async Task ResumeAsync(CancellationToken ct = default)
    {
        if (State != JobState.Paused)
            return;

        // Release the feed hold, then let the parked loop continue. Never start a
        // second loop - that would stream every remaining line twice.
        SetState(JobState.Running);
        await _grbl.CycleStartAsync(ct).ConfigureAwait(false);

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
        bool wasActive = State is JobState.Running or JobState.Paused;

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

                // Honour a feed hold before sending anything new.
                while (State == JobState.Paused)
                    await Task.Delay(50, token).ConfigureAwait(false);

                var ack = await _streamer
                    .SendAndAwaitAckAsync(_lines[_currentLine], token, () => State == JobState.Paused)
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
            _streamer.Detach();
            _runCts = null;
            _runTask = null;
        }
    }

    private void SetState(JobState newState)
    {
        if (State == newState)
            return;

        State = newState;
        StateChanged?.Invoke(this, newState);
    }
}