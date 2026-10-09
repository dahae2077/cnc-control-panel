using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Job;

/// <summary>
/// Tests for GCodeStreamer: stop-and-wait acknowledgement handling shared by
/// job streaming and manual sends. The fake protocol classifies its lines with the real Grbl
/// classifier, so what counts as an acknowledgement is exercised here too.
/// </summary>
public class GCodeStreamerTests
{
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();

    public GCodeStreamerTests() =>
        _controller.ClassifyResponse(Arg.Any<string>())
                   .Returns(ci => GrblResponseClassifier.Classify(ci.Arg<string>()));

    /// <summary>Answer the next SendLineAsync with the given response lines.</summary>
    private void RespondWith(params string[] responses)
    {
        _controller.When(g => g.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
             .Do(_ =>
             {
                 foreach (string response in responses)
                     _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, response);
             });
    }

    private GCodeStreamer Create(TimeSpan? timeout = null) =>
        new(_controller, timeout ?? TimeSpan.FromSeconds(5));

    [Fact]
    public async Task ReturnsAcknowledged_OnOk()
    {
        RespondWith("ok");
        var streamer = Create();
        streamer.Attach();

        var ack = await streamer.SendAndAwaitAckAsync("G21");

        ack.Should().Be(GCodeStreamer.LineAck.Acknowledged);
    }

    [Fact]
    public async Task ReturnsRejected_OnError()
    {
        RespondWith("error:20");
        var streamer = Create();
        streamer.Attach();

        var ack = await streamer.SendAndAwaitAckAsync("G99");

        ack.Should().Be(GCodeStreamer.LineAck.Rejected);
    }

    [Fact]
    public async Task ReturnsRejected_OnAlarm()
    {
        RespondWith("ALARM:2");
        var streamer = Create();
        streamer.Attach();

        var ack = await streamer.SendAndAwaitAckAsync("G0 Z-100");

        ack.Should().Be(GCodeStreamer.LineAck.Rejected);
    }

    [Fact]
    public async Task IgnoresLinesThatAreNotAcknowledgements()
    {
        // "[MSG:...]" and parser-state lines must not be mistaken for an ack.
        RespondWith("[MSG:Probe connected]", "[GC:G0 G54]", "ok");
        var streamer = Create();
        streamer.Attach();

        var ack = await streamer.SendAndAwaitAckAsync("G21");

        ack.Should().Be(GCodeStreamer.LineAck.Acknowledged);
    }

    /// <summary>
    /// A blank line is a valid program line (files are full of them) but
    /// <c>GrblProtocol.SendLineAsync</c> does not transmit it, so no acknowledgement can ever
    /// arrive. Waiting for one stalled the stream for the whole ack timeout and then failed the
    /// job on it — the app died at line 7 of the test fixture (blank), right after "G0 Z10".
    /// </summary>
    [Fact]
    public async Task BlankLine_IsAcknowledged_WithoutWaiting()
    {
        // Nothing is transmitted, so no "ok" will arrive.
        RespondWith();
        var streamer = Create(TimeSpan.FromMilliseconds(60));
        streamer.Attach();

        var ack = await streamer.SendAndAwaitAckAsync("   ", keepWaitingWhenLate: () => false);

        ack.Should().Be(GCodeStreamer.LineAck.Acknowledged);
        await _controller.DidNotReceive().SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReturnsTimedOut_WhenNothingArrives()
    {
        RespondWith();
        var streamer = Create(TimeSpan.FromMilliseconds(60));
        streamer.Attach();

        var ack = await streamer.SendAndAwaitAckAsync("G21", keepWaitingWhenLate: () => false);

        ack.Should().Be(GCodeStreamer.LineAck.TimedOut);
    }

    [Fact]
    public async Task KeepsWaiting_WhenCallbackRequestsIt()
    {
        // Simulates a feed hold: the acknowledgement only arrives after the
        // callback asked to keep waiting once.
        int lateCallbacks = 0;
        bool sent = false;

        _controller.When(g => g.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
             .Do(_ => sent = true);

        var streamer = Create(TimeSpan.FromMilliseconds(60));
        streamer.Attach();

        var ack = await streamer.SendAndAwaitAckAsync("G1 X10", keepWaitingWhenLate: () =>
        {
            lateCallbacks++;
            if (lateCallbacks > 1)
                return false;

            _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, "ok");
            return true;
        });

        ack.Should().Be(GCodeStreamer.LineAck.Acknowledged);
        lateCallbacks.Should().Be(1);
        sent.Should().BeTrue();
    }

    [Fact]
    public async Task Throws_WhenCancelled()
    {
        RespondWith();
        var streamer = Create(TimeSpan.FromSeconds(30));
        streamer.Attach();
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromMilliseconds(40));

        var act = async () => await streamer.SendAndAwaitAckAsync("G21", cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Detach_StopsListening()
    {
        RespondWith("ok");
        var streamer = Create(TimeSpan.FromMilliseconds(60));
        streamer.Attach();
        streamer.Detach();

        var ack = await streamer.SendAndAwaitAckAsync("G21", keepWaitingWhenLate: () => false);

        ack.Should().Be(GCodeStreamer.LineAck.TimedOut);
    }

    /// <summary>
    /// The streamer serves a job and a macro at once, so listening is counted: one caller leaving must
    /// not take the acknowledgement away from the other. Measured shape of the defect this pins — a
    /// macro pressed mid-job attached, and its detach stopped the job's listening, so the run then
    /// waited out the acknowledgement timeout and failed on a line the controller had answered.
    /// </summary>
    [Fact]
    public async Task OneCallerDetaching_LeavesTheOthersListening()
    {
        RespondWith("ok");
        var streamer = Create(TimeSpan.FromMilliseconds(200));

        streamer.Attach();      // the job
        streamer.Attach();      // the macro
        streamer.Detach();      // the macro is done

        var ack = await streamer.SendAndAwaitAckAsync("G21");

        ack.Should().Be(GCodeStreamer.LineAck.Acknowledged,
            "the job is still sending, so its acknowledgements must still be heard");
    }

    [Fact]
    public async Task ListeningStopsOnlyWhenEveryCallerHasDetached()
    {
        RespondWith("ok");
        var streamer = Create(TimeSpan.FromMilliseconds(60));

        streamer.Attach();
        streamer.Attach();
        streamer.Detach();
        streamer.Detach();

        // Re-attaching after everyone left starts a fresh subscription, so the count is not what is
        // tested here — what is tested is that the last detach really did stop listening.
        streamer.Attach();
        streamer.Attach();
        streamer.Detach();

        var ack = await streamer.SendAndAwaitAckAsync("G21");

        ack.Should().Be(GCodeStreamer.LineAck.Acknowledged);

        streamer.Detach();

        var silent = await streamer.SendAndAwaitAckAsync("G21", keepWaitingWhenLate: () => false);

        silent.Should().Be(GCodeStreamer.LineAck.TimedOut,
            "with no listener left nothing answers a line");
    }

    [Fact]
    public async Task AnAcknowledgementCancelledByDispose_IsNotRetriedWhileTheCallerKeepsWaiting()
    {
        // Regression: the host disposes the streamer while a job is parked at a manual tool change.
        // Dispose cancels the pending acknowledgement, and the parked job keeps asking to wait, so
        // the wait loop retried an already-cancelled task - measured at about 200,000 iterations per
        // second on a pool thread. Shutdown then never finished (the app blocks on the host stopping)
        // and the window stayed frozen.
        RespondWith();
        var streamer = Create(TimeSpan.FromSeconds(30));
        streamer.Attach();

        int waited = 0;
        Task<GCodeStreamer.LineAck> pending = streamer.SendAndAwaitAckAsync(
            "G0 X1", CancellationToken.None, () =>
            {
                Interlocked.Increment(ref waited);
                return true;
            });

        // Let it enter the ack wait, then dispose as the host does on shutdown.
        await Task.Delay(50);
        streamer.Dispose();

        var act = async () => await pending.WaitAsync(TimeSpan.FromSeconds(5));

        await act.Should().ThrowAsync<OperationCanceledException>();
        waited.Should().BeLessThan(100, "a cancelled acknowledgement must not be retried in a loop");
    }
}
