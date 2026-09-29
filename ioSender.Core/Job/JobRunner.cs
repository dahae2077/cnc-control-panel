/*
 * JobRunner.cs - part of ioSender Core library
 *
 * v0.02 / 2025-09-30 / Io Engineering (Terje Io)
 */

using ioSender.Core.Grbl;

namespace ioSender.Core.Job;

/// <summary>
/// Streams a GCode file to the controller one line at a time.
/// <para>
/// Flow control is stop-and-wait: a line is only sent after the previous one was
/// acknowledged by the controller, so no character counting is needed and the
/// controller buffers cannot be overrun.
/// </para>
/// <para>
/// Acknowledgements are matched on the <see cref="IGrblProtocol.ResponseReceived"/>
/// stream rather than through <c>SendAndWaitAsync</c>, because the latter hands the
/// next response line to the next waiter (FIFO) and would be satisfied by
/// non-acknowledgement lines such as <c>[MSG:...]</c>.
/// </para>
/// </summary>
public sealed class JobRunner : IJobRunner
{
    /// <summary>How long to wait for an "ok" before treating the job as failed.</summary>
    private const int AckTimeoutMs = 30_000;

    private readonly IGrblProtocol _grbl;
    private readonly List<string> _lines = new();

    private int _currentLine;
    private CancellationTokenSource? _runCts;
    private Task? _runTask;
    private TaskCompletionSource<bool>? _ack;
    private bool _listening;

    public JobRunner(IGrblProtocol grbl)
    {
        _grbl = grbl;
    }

    /// <inheritdoc />
    public JobState State { get; private set; } = JobState.Idle;

    /// <inheritdoc />
    public int CurrentLine => _currentLine;

    /// <inheritdoc />
    public event EventHandler<JobState>? StateChanged;

    /// <inheritdoc />
    public event EventHandler<int>? LineCompleted;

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
        return Task.CompletedTask;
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

        Listen(subscribe: true);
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

                if (!await SendAndAwaitAckAsync(_lines[_currentLine], token).ConfigureAwait(false))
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
            Listen(subscribe: false);
            _runCts = null;
            _runTask = null;
        }
    }

    /// <summary>Send one line and wait for its acknowledgement.</summary>
    private async Task<bool> SendAndAwaitAckAsync(string line, CancellationToken ct)
    {
        var ack = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _ack = ack;

        try
        {
            await _grbl.SendLineAsync(line, ct).ConfigureAwait(false);

            while (true)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(AckTimeoutMs);

                try
                {
                    return await ack.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // A late ack is expected while a feed hold is active (a long
                    // move only completes after cycle start). Keep waiting in that
                    // case, otherwise report failure.
                    if (State == JobState.Paused)
                        continue;

                    return false;
                }
            }
        }
        finally
        {
            _ack = null;
        }
    }

    // ── Protocol plumbing ───────────────────────────────

    private void Listen(bool subscribe)
    {
        if (_listening == subscribe)
            return;

        if (subscribe)
            _grbl.ResponseReceived += OnResponse;
        else
            _grbl.ResponseReceived -= OnResponse;

        _listening = subscribe;
    }

    private void OnResponse(object? sender, string data)
    {
        string text = data.Trim();
        if (text.Length == 0)
            return;

        if (text.Equals("ok", StringComparison.OrdinalIgnoreCase))
            _ack?.TrySetResult(true);
        else if (text.StartsWith("error:", StringComparison.OrdinalIgnoreCase) ||
                 text.StartsWith("ALARM:", StringComparison.OrdinalIgnoreCase))
            _ack?.TrySetResult(false);

        // Any other line ([MSG:], [PRT:], [GC:], status reports) does not
        // acknowledge a program line, so it is ignored here.
    }

    private void SetState(JobState newState)
    {
        if (State == newState)
            return;

        State = newState;
        StateChanged?.Invoke(this, newState);
    }
}