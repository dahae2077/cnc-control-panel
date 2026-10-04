/*
 * GCodeStreamer.cs - part of ioSender Core library
 *
 * v0.01 / 2025-09-30 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Grbl;

namespace GrblPilot.Core.Job;

/// <summary>
/// Writes GCode lines with stop-and-wait flow control: a line is only written
/// once the controller acknowledged the previous one, so no character counting
/// is needed and the controller buffers cannot be overrun.
/// <para>
/// Acknowledgements are classified on the <see cref="IGrblProtocol.ResponseReceived"/>
/// stream rather than through <c>SendAndWaitAsync</c>, because the latter hands the
/// next response line to the next waiter (FIFO) and would be satisfied by
/// non-acknowledgement lines such as <c>[MSG:...]</c>.
/// </para>
/// <para>
/// Only one line may be outstanding at a time across the whole application, so a
/// job and a manual send can never interleave their acknowledgements.
/// </para>
/// </summary>
public sealed class GCodeStreamer : IDisposable
{
    /// <summary>Outcome of sending a single line.</summary>
    public enum LineAck
    {
        /// <summary>The controller answered "ok".</summary>
        Acknowledged,

        /// <summary>The controller answered "error:N" or "ALARM:N".</summary>
        Rejected,

        /// <summary>No acknowledgement arrived in time.</summary>
        TimedOut
    }

    /// <summary>Default time to wait for an acknowledgement before giving up.</summary>
    public static readonly TimeSpan DefaultAckTimeout = TimeSpan.FromSeconds(30);

    private readonly IGrblProtocol _grbl;
    private readonly TimeSpan _ackTimeout;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private TaskCompletionSource<bool>? _ack;
    private bool _listening;
    private bool _disposed;

    public GCodeStreamer(IGrblProtocol grbl, TimeSpan? ackTimeout = null)
    {
        _grbl = grbl;
        _ackTimeout = ackTimeout ?? DefaultAckTimeout;
    }

    /// <summary>Start listening for acknowledgements. Safe to call repeatedly.</summary>
    public void Attach()
    {
        if (_listening || _disposed)
            return;

        _grbl.ResponseReceived += OnResponse;
        _listening = true;
    }

    /// <summary>Stop listening for acknowledgements. Safe to call repeatedly.</summary>
    public void Detach()
    {
        if (!_listening)
            return;

        _grbl.ResponseReceived -= OnResponse;
        _listening = false;
    }

    /// <summary>
    /// Write one line and wait for its acknowledgement.
    /// </summary>
    /// <param name="line">GCode line to send.</param>
    /// <param name="ct">Cancels the wait.</param>
    /// <param name="keepWaitingWhenLate">
    /// Consulted when the acknowledgement does not arrive within
    /// <see cref="DefaultAckTimeout"/>. Return true to keep waiting - a feed hold during
    /// a long move delays the acknowledgement until cycle start - or false to
    /// report <see cref="LineAck.TimedOut"/>.
    /// <para>
    /// Waiting through a hold is safe because "keep waiting" can no longer mean "wait for ever":
    /// a controller that stops answering altogether is noticed by
    /// <see cref="Communication.ILinkWatchdog"/>, which ends the run (docs/project-status.md §3.9).
    /// </para>
    /// </param>
    public async Task<LineAck> SendAndAwaitAckAsync(
        string line,
        CancellationToken ct = default,
        Func<bool>? keepWaitingWhenLate = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // GrblProtocol.SendLineAsync does not transmit a blank line, so no acknowledgement can
        // ever arrive for one. Waiting for it parked the job on the first blank line of the file
        // until the ack timeout fired and then failed it. Sending a blank line is a no-op for the
        // controller, so answer it here instead of on the wire.
        if (string.IsNullOrWhiteSpace(line))
            return LineAck.Acknowledged;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var ack = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ack = ack;

            await _grbl.SendLineAsync(line, ct).ConfigureAwait(false);

            while (true)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(_ackTimeout);

                try
                {
                    bool ok = await ack.Task.WaitAsync(timeout.Token).ConfigureAwait(false);
                    return ok ? LineAck.Acknowledged : LineAck.Rejected;
                }
                // Only the acknowledgement timing out is worth waiting through - a feed hold or a
                // manual tool change delays it until cycle start. Anything else that ends the wait,
                // such as Dispose cancelling the pending acknowledgement, must not be retried: the
                // task is already cancelled, so every retry throws immediately while
                // keepWaitingWhenLate() keeps saying "keep waiting" for as long as the job is parked.
                // That spun a pool thread at ~200,000 iterations per second for as long as the app
                // ran, so the host could not shut down and the window stayed frozen.
                catch (OperationCanceledException)
                    when (timeout.IsCancellationRequested && !ct.IsCancellationRequested)
                {
                    if (keepWaitingWhenLate?.Invoke() == true)
                        continue;

                    return LineAck.TimedOut;
                }
            }
        }
        finally
        {
            _ack = null;

            // The streamer can be disposed while a run is still unwinding (the app is closing).
            // Releasing the disposed gate then threw out of the run loop and surfaced as an
            // unhandled exception during shutdown.
            try { _gate.Release(); }
            catch (ObjectDisposedException) { }
        }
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

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Detach();
        _ack?.TrySetCanceled();
        _gate.Dispose();
    }
}