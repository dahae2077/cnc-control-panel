using System.Collections.Concurrent;
using FluentAssertions;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using NSubstitute;
using Xunit;

namespace GrblPilot.Core.Tests.Communication;

/// <summary>
/// The contract that keeps a quiet controller from hanging the app: the operator is told the link
/// went silent, and the run is given up on instead of waiting for ever (see ILinkWatchdog).
/// </summary>
public class LinkWatchdogTests
{
    private static readonly TimeSpan Warn = TimeSpan.FromMilliseconds(60);
    private static readonly TimeSpan Fail = TimeSpan.FromMilliseconds(240);
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(20);

    [Fact]
    public async Task SilenceIsReportedOnceTheLinkGoesQuiet()
    {
        var controller = Substitute.For<IControllerProtocol>();
        using var watchdog = new LinkWatchdog(controller, Warn, Fail, Tick);
        var seen = new ConcurrentQueue<int>();
        watchdog.SilenceChanged += (_, seconds) => seen.Enqueue(seconds);

        watchdog.Start();
        await Task.Delay(180);

        seen.Should().NotBeEmpty();
        seen.Should().OnlyContain(seconds => seconds > 0);
    }

    [Fact]
    public async Task TrafficFromTheControllerClearsTheWarning()
    {
        var controller = Substitute.For<IControllerProtocol>();
        using var watchdog = new LinkWatchdog(controller, Warn, Fail, Tick);
        var seen = new ConcurrentQueue<int>();
        watchdog.SilenceChanged += (_, seconds) => seen.Enqueue(seconds);

        watchdog.Start();
        await Task.Delay(140);

        // A status report is the controller answering the polling: the link is alive.
        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            controller, new ControllerState { State = ControllerStatus.Run });
        await Task.Delay(80);

        seen.Should().Contain(0, "the warning has to go away when the controller answers again");
    }

    [Fact]
    public async Task ALinkThatStaysQuietIsGivenUpOn()
    {
        var controller = Substitute.For<IControllerProtocol>();
        using var watchdog = new LinkWatchdog(controller, Warn, Fail, Tick);
        var lost = 0;
        watchdog.LinkLost += (_, _) => Interlocked.Increment(ref lost);

        watchdog.Start();
        await Task.Delay(400);

        lost.Should().Be(1, "a run must not wait for a controller that never answers again");
    }

    [Fact]
    public async Task SilenceOutsideARunIsNotAFault()
    {
        var controller = Substitute.For<IControllerProtocol>();
        using var watchdog = new LinkWatchdog(controller, Warn, Fail, Tick);
        var lost = 0;
        watchdog.LinkLost += (_, _) => Interlocked.Increment(ref lost);

        // Nothing is running: a quiet controller is the normal case, not a lost link.
        watchdog.Start();
        await Task.Delay(120);
        watchdog.Stop();
        await Task.Delay(400);

        lost.Should().Be(0);
        watchdog.SilentSeconds.Should().Be(0);
    }
}
