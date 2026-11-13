/*
 * LinkLossRealMachineTests.cs - part of GrblPilot real-hardware tests
 *
 * The link watchdog was only pinned against the simulator's DropConnection. This is the same
 * requirement measured on the real controller: a sender with a program in flight whose link goes
 * quiet must tell the operator (10 s) and must end the run by itself instead of waiting for ever.
 *
 * The link is cut through LinkBlackhole — the sender's socket stays open and silent, which is what a
 * pulled cable looks like. Nothing moves: the program is `$G` lines, and they are written after the
 * cut, so the controller never receives them.
 *
 * Two paths, because the code has two:
 *   · running  — GCodeStreamer's acknowledgement timeout (30 s) ends the run first;
 *   · held     — the streamer keeps waiting through a hold, so the watchdog's 60 s LinkLost ends it.
 * The measurements are written down in agent/specs/real-machine.md.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Collections.Concurrent;
using System.Diagnostics;
using FluentAssertions;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using Xunit.Abstractions;

namespace GrblPilot.RealMachineTests;

/// <summary>
/// The real link going quiet, measured with the app's own assembly (CommunicationService +
/// GrblProtocol + GCodeStreamer + JobRunner + LinkWatchdog) and the production thresholds.
/// </summary>
public class LinkLossRealMachineTests(ITestOutputHelper output)
{
    private static readonly TimeSpan ErrorWithin = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan LostWithin = TimeSpan.FromSeconds(75);
    private static readonly TimeSpan IdleWithin = TimeSpan.FromSeconds(15);

    [RealMachineFact]
    public async Task ARunningJob_OnARealLinkThatGoesQuiet_WarnsAtTenSeconds_AndEndsAtTheAckTimeout()
    {
        await using RealLink link = await RealLink.OpenAsync(output);

        var silence = new ConcurrentQueue<(int Seconds, double At)>();
        int lost = 0;

        link.Runner.ControllerSilence += (_, seconds) => silence.Enqueue((seconds, link.Elapsed));
        link.Watchdog.LinkLost += (_, _) => Interlocked.Increment(ref lost);

        // The cable comes out. The sender's socket is still open; the controller will not say
        // another word. The clock starts here so every number below is seconds of silence.
        link.Relay.Cut();
        link.RestartClock();

        link.Runner.LoadProgram(["$G", "$G", "$G"], "real link loss — running");

        Task run = link.Runner.StartAsync();
        await run.WaitAsync(ErrorWithin);

        double endedAt = link.Elapsed;
        (int warnSeconds, double warnAt) = FirstWarning(silence);

        link.Runner.State.Should().Be(JobState.Error,
            "a run must not wait for a controller that stopped answering");

        warnSeconds.Should().BeInRange(10, 12,
            "the operator is told after ten seconds of silence");
        warnAt.Should().BeInRange(9.5, 12.5);

        endedAt.Should().BeInRange(28, 38,
            "a running job gives up when its acknowledgement times out (30 s) — the 60 s link-lost " +
            "is the backstop for a run the streamer is still waiting on");

        Volatile.Read(ref lost).Should().Be(0,
            "the run ended before the sixty-second link-lost threshold");

        output.WriteLine($"running: warning at {warnAt:0.0} s ({warnSeconds} s of silence); " +
                         $"job Error at {endedAt:0.0} s; link-lost fired {lost} time(s)");

        // The transport still calls the link open — nothing but the watchdog says the cable is out.
        link.Comms.ActiveStream!.IsOpen.Should().BeTrue(
            "a silent TCP socket stays open: the operator learns about the cut from the warning, " +
            "not from the connection state");

        // Reconnect the way the operator does: connect again to the fixed endpoint. The app has no
        // automatic reconnect; this is the path after the run has been given up on.
        await link.ReconnectAsync();
        output.WriteLine($"reconnected directly to {RealMachineEndpoint.ConnectionString}");
    }

    [RealMachineFact]
    public async Task AHeldRun_OnARealLinkThatGoesQuiet_IsEndedByTheSixtySecondWatchdog()
    {
        await using RealLink link = await RealLink.OpenAsync(output);

        var silence = new ConcurrentQueue<(int Seconds, double At)>();
        int lost = 0;

        link.Runner.ControllerSilence += (_, seconds) => silence.Enqueue((seconds, link.Elapsed));
        link.Watchdog.LinkLost += (_, _) => Interlocked.Increment(ref lost);

        link.Relay.Cut();
        link.RestartClock();

        link.Runner.LoadProgram(["$G", "$G", "$G"], "real link loss — held");

        Task run = link.Runner.StartAsync();
        await Task.Delay(200);

        // A held run has no acknowledgement timeout: the streamer is told to keep waiting while the
        // job is paused, because a hold delays the acknowledgement until cycle start. The watchdog
        // is the only thing left that can end it — which is the path the 60 s threshold exists for.
        await link.Runner.PauseAsync();
        link.Runner.State.Should().Be(JobState.Paused);

        await run.WaitAsync(LostWithin);

        double endedAt = link.Elapsed;

        // The runner's own LinkLost handler is subscribed before this test's (it is wired in the
        // JobRunner constructor) and it cancels the run, so the run task can complete a moment
        // before the event multicast reaches the counter below.
        await WaitUntilAsync(() => Volatile.Read(ref lost) == 1, TimeSpan.FromSeconds(2));

        (int warnSeconds, double warnAt) = FirstWarning(silence);

        output.WriteLine($"held: warning at {warnAt:0.0} s ({warnSeconds} s of silence); " +
                         $"job Error at {endedAt:0.0} s; link-lost fired {lost} time(s)");

        link.Runner.State.Should().Be(JobState.Error,
            "a held run with a dead link must still end instead of holding for ever");

        warnSeconds.Should().BeInRange(10, 12, "the warning still comes after ten seconds");
        warnAt.Should().BeInRange(9.5, 12.5);

        Volatile.Read(ref lost).Should().Be(1,
            "the sixty-second link-lost is what ended the held run");

        endedAt.Should().BeInRange(58, 70,
            "a held run is given up on after sixty seconds of silence, not after the 30 s ack timeout");
    }

    /// <summary>Wait for an event that the run's own unwinding can deliver just after it ends.</summary>
    private static async Task WaitUntilAsync(Func<bool> condition, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline && !condition())
            await Task.Delay(20);
    }

    private static (int Seconds, double At) FirstWarning(ConcurrentQueue<(int Seconds, double At)> silence)
    {
        (int Seconds, double At)[] events = silence.ToArray();
        events.Should().NotBeEmpty("the watchdog must announce the silence");

        return events.First(e => e.Seconds > 0);
    }

    /// <summary>
    /// The app's assembly over one relayed link: the same protocol, streamer, runner and watchdog
    /// the app composes in DI, with their production thresholds (10 s / 60 s / 30 s).
    /// </summary>
    private sealed class RealLink : IAsyncDisposable
    {
        private readonly Stopwatch _clock = new();
        private readonly ITestOutputHelper _output;

        private RealLink(LinkBlackhole relay, GrblProtocol protocol, LinkWatchdog watchdog,
                         GCodeStreamer streamer, JobRunner runner, CommunicationService comms,
                         ITestOutputHelper output)
        {
            Relay = relay;
            Protocol = protocol;
            Watchdog = watchdog;
            Streamer = streamer;
            Runner = runner;
            Comms = comms;
            _output = output;
        }

        public LinkBlackhole Relay { get; }
        public GrblProtocol Protocol { get; }
        public LinkWatchdog Watchdog { get; }
        public GCodeStreamer Streamer { get; }
        public JobRunner Runner { get; }
        public CommunicationService Comms { get; }

        /// <summary>Seconds since <see cref="RestartClock"/> — the moment the link was cut.</summary>
        public double Elapsed => _clock.Elapsed.TotalSeconds;

        public static async Task<RealLink> OpenAsync(ITestOutputHelper output)
        {
            var relay = LinkBlackhole.Start(RealMachineEndpoint.Host, RealMachineEndpoint.Port);
            var protocol = new GrblProtocol(new NullCommunicationStream());
            var watchdog = new LinkWatchdog(protocol);
            var streamer = new GCodeStreamer(protocol);
            var runner = new JobRunner(protocol, streamer, watchdog);
            var comms = new CommunicationService(
                [new TelnetStreamConnector(new StreamFactory(), RealMachineEndpoint.StreamType,
                                           RealMachineEndpoint.Port)],
                protocol);

            try
            {
                await comms.ConnectAsync(RealMachineEndpoint.StreamType, relay.ConnectionString);
                await relay.WaitForLinkAsync();

                comms.ActiveStream?.IsOpen.Should().BeTrue(
                    $"cannot reach the relay at {relay.ConnectionString}: {comms.LastError ?? "no answer"}");

                var link = new RealLink(relay, protocol, watchdog, streamer, runner, comms, output);
                await link.RequireMachineAsync();

                return link;
            }
            catch
            {
                streamer.Dispose();
                watchdog.Dispose();
                protocol.Dispose();
                comms.Dispose();
                relay.Dispose();
                throw;
            }
        }

        /// <summary>Identify the controller and wait for Idle — through the relay, or directly.</summary>
        public async Task RequireMachineAsync()
        {
            ControllerIdentity? identity = await Protocol.GetIdentityAsync();

            identity.Should().NotBeNull(
                $"the link must reach the real controller at {RealMachineEndpoint.Host}:" +
                $"{RealMachineEndpoint.Port} — no identity means no relayed controller");

            _output.WriteLine($"controller: {identity!.Version}");

            await WaitForIdleAsync(Protocol, IdleWithin);
        }

        public async Task ReconnectAsync()
        {
            await Comms.ConnectAsync(RealMachineEndpoint.StreamType, RealMachineEndpoint.ConnectionString);

            Comms.ActiveStream?.IsOpen.Should().BeTrue(
                $"cannot reconnect to {RealMachineEndpoint.ConnectionString}: " +
                $"{Comms.LastError ?? "no answer"}");

            await RequireMachineAsync();
        }

        public void RestartClock() => _clock.Restart();

        public async ValueTask DisposeAsync()
        {
            try { await Comms.DisconnectAsync(); } catch { }
            Comms.Dispose();
            Streamer.Dispose();
            Watchdog.Dispose();
            Protocol.Dispose();
            Relay.Dispose();
        }
    }

    /// <summary>Ask for a status report and wait for the answer this request caused.</summary>
    private static async Task<ControllerState> ReadStateAsync(IControllerProtocol protocol, TimeSpan timeout)
    {
        var tcs = new TaskCompletionSource<ControllerState>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnState(object? sender, ControllerState state) => tcs.TrySetResult(state);

        protocol.StateChanged += OnState;
        try
        {
            await protocol.StatusReportAsync();
            return await tcs.Task.WaitAsync(timeout);
        }
        finally
        {
            protocol.StateChanged -= OnState;
        }
    }

    /// <summary>Poll until the machine reports Idle and two reports put it in the same place.</summary>
    private static async Task<ControllerState> WaitForIdleAsync(IControllerProtocol protocol, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        ControllerState last = new();

        while (DateTime.UtcNow < deadline)
        {
            last = await ReadStateAsync(protocol, TimeSpan.FromSeconds(5));

            if (last.IsAlarmed)
                throw new InvalidOperationException(
                    $"The controller alarmed (state {last.State}); stop and clear it at the machine.");

            if (last.State == ControllerStatus.Idle)
                return last;

            await Task.Delay(100);
        }

        throw new TimeoutException(
            $"The machine did not come to rest within {timeout.TotalSeconds:0} s (last state {last.State}).");
    }
}
