/*
 * ProbeRunner.cs - part of ioSender Core library
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Probing;

/// <summary>
/// The one place a probe is run: it sends the line, waits for the answer the controller gives it, and
/// turns that answer into a <see cref="ProbeResult"/>.
/// </summary>
/// <remarks>
/// The answer arrives as an event from the link's receive thread, so this subscribes for the duration of
/// one probe and unsubscribes again — a probe run from the panel must not react to something a program
/// did an hour later.
/// </remarks>
public sealed class ProbeRunner : IProbeRunner
{
    private readonly IControllerProtocol _controller;

    public ProbeRunner(IControllerProtocol controller) => _controller = controller;

    /// <inheritdoc />
    public async Task<ProbeResult> RunAsync(ProbeRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!request.IsValid)
            return ProbeResult.Aborted("the probe has no travel or no feed");

        var completion = new TaskCompletionSource<ProbeResult>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        void OnProbe(object? sender, string report) => completion.TrySetResult(ProbeResult.FromReport(report));
        void OnAlarm(object? sender, int code) => completion.TrySetResult(ProbeResult.FromAlarmCode(code));
        void OnError(object? sender, int code) => completion.TrySetResult(ProbeResult.Rejected(code));
        void OnReset(object? sender, EventArgs args) =>
            completion.TrySetResult(ProbeResult.Aborted("the controller reset"));

        _controller.ProbeCompleted += OnProbe;
        _controller.AlarmReceived += OnAlarm;
        _controller.ErrorReceived += OnError;
        _controller.ResetReceived += OnReset;

        try
        {
            await _controller.SendLineAsync(ProbeCommand.Build(request), ct).ConfigureAwait(false);

            // The probe went out relative, and the distance mode is modal on the controller: put it back
            // before anything else can be run in G91 behind the operator's back.
            await _controller.SendLineAsync(ProbeCommand.AbsoluteDistanceMode, ct).ConfigureAwait(false);

            return await completion.Task.WaitAsync(TimeoutFor(request), ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return ProbeResult.Aborted("cancelled");
        }
        catch (TimeoutException)
        {
            return ProbeResult.Aborted("the controller did not answer");
        }
        finally
        {
            _controller.ProbeCompleted -= OnProbe;
            _controller.AlarmReceived -= OnAlarm;
            _controller.ErrorReceived -= OnError;
            _controller.ResetReceived -= OnReset;
        }
    }

    /// <summary>
    /// How long to wait for the probe to finish. The travel and the feed set the budget — with room to
    /// spare, because the planner may still have had blocks in front of it — and it is bounded at both
    /// ends: a panel that waits for ever on a controller that stopped answering is the defect the link
    /// watchdog exists to prevent (docs/project-status.md §3.9), and a probe is not exempt from it.
    /// </summary>
    private static TimeSpan TimeoutFor(ProbeRequest request)
    {
        double seconds = request.Distance / request.FeedRate * 60d * 2d + 15d;

        return TimeSpan.FromSeconds(Math.Clamp(seconds, 20d, 300d));
    }
}
