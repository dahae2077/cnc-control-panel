/*
 * GCodeStreamer.cs - part of ioSender Core library
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Job;

/// <summary>
/// Writes GCode lines with stop-and-wait flow control: a line is only written
/// once the controller acknowledged the previous one, so no character counting
/// is needed and the controller buffers cannot be overrun.
/// <para>
/// Acknowledgements are classified on the <see cref="IControllerProtocol.ResponseReceived"/>
/// stream rather than through <c>SendAndWaitAsync</c>, because the latter hands the
/// next response line to the next waiter (FIFO) and would be satisfied by
/// non-acknowledgement lines such as <c>[MSG:...]</c>.
/// </para>
/// <para>
/// What an acknowledgement and a rejection look like on the wire is the protocol's business
/// (<see cref="IControllerProtocol.ClassifyResponse"/>): the streamer only acts on the meaning.
/// Only one line may be outstanding at a time across the whole application, so a job and a manual
/// send can never interleave their acknowledgements.
/// </para>
/// </summary>
public sealed class GCodeStreamer : IDisposable
{
    /// <summary>Outcome of sending a single line.</summary>
    public enum LineAck
    {
        /// <summary>The controller answered "ok".</summary>
        Acknowledged,

        /// <summary>The controller refused the line (an error or an alarm).</summary>
        Rejected,

        /// <summary>No acknowledgement arrived in time.</summary>
        TimedOut
    }

    /// <summary>Default time to wait for an acknowledgement before giving up.</summary>
    private static readonly TimeSpan DefaultAckTimeout = TimeSpan.FromSeconds(30);

    private readonly IControllerProtocol _controller;
    private readonly TimeSpan _ackTimeout;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private volatile TaskCompletionSource<bool>? _ack;
    private volatile bool _disposed;

    /// <summary>How many callers are listening. One streamer serves a job and a macro at once.</summary>
    private readonly object _listeners = new();
    private int _attached;

    public GCodeStreamer(IControllerProtocol controller, TimeSpan? ackTimeout = null)
    {
        _controller = controller;
        _ackTimeout = ackTimeout ?? DefaultAckTimeout;
    }

    /// <summary>
    /// Start listening for acknowledgements. Safe to call repeatedly: the streamer serves whoever is
    /// sending — a running job and a macro the operator pressed are two callers, and each of them
    /// attaching is one listener, not two subscriptions.
    /// </summary>
    public void Attach()
    {
        lock (_listeners)
        {
            if (_disposed)
                return;

            if (_attached++ == 0)
                _controller.ResponseReceived += OnResponse;
        }
    }

    /// <summary>
    /// Stop listening once <b>every</b> caller has detached. Stopping at the first detach would take
    /// the acknowledgement away from a job that is still streaming (the macro runner's attach/detach
    /// around its own lines is the caller that made this a count).
    /// </summary>
    public void Detach()
    {
        lock (_listeners)
        {
            if (_attached == 0)
                return;

            if (--_attached == 0)
                _controller.ResponseReceived -= OnResponse;
        }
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
    /// <see cref="Communication.ILinkWatchdog"/>, which ends the run.
    /// </para>
    /// </param>
    public async Task<LineAck> SendAndAwaitAckAsync(
        string line,
        CancellationToken ct = default,
        Func<bool>? keepWaitingWhenLate = null)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // The protocol does not transmit a blank line, so no acknowledgement can ever arrive for
        // one. Sending a blank line is a no-op for the controller, so answer it here.
        if (string.IsNullOrWhiteSpace(line))
            return LineAck.Acknowledged;

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var ack = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ack = ack;

            await _controller.SendLineAsync(line, ct).ConfigureAwait(false);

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
                // such as Dispose cancelling the pending acknowledgement, must not be retried.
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
            try { _gate.Release(); }
            catch (ObjectDisposedException) { }
        }
    }

    private void OnResponse(object? sender, string data)
    {
        // The protocol decides what a line means; a report, a [MSG:], a [GC:] is chatter, not an
        // answer to a program line, so nothing happens for one.
        switch (_controller.ClassifyResponse(data))
        {
            case ResponseKind.Acknowledgement:
                _ack?.TrySetResult(true);
                break;

            case ResponseKind.Rejection:
                _ack?.TrySetResult(false);
                break;
        }
    }

    public void Dispose()
    {
        lock (_listeners)
        {
            if (_disposed)
                return;

            _disposed = true;

            // Every caller's listening ends here, whatever any of them still holds: the subscriptions
            // go, not one of the counts.
            if (_attached > 0)
            {
                _controller.ResponseReceived -= OnResponse;
                _attached = 0;
            }
        }

        _ack?.TrySetCanceled();
        _gate.Dispose();
    }
}
