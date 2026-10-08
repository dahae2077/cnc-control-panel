using GrblPilot.Core.Probing;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Tests.Probing;

/// <summary>
/// One probe, end to end against a fake controller: what goes out, what comes back, and what the panel
/// is told. Every way it can end is pinned, because a probe that never comes back is a panel that
/// never comes back (docs/project-status.md §3.9).
/// </summary>
public class ProbeRunnerTests
{
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();
    private readonly List<string> _sent = new();

    public ProbeRunnerTests() =>
        _controller.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
             .Returns(ci =>
             {
                 _sent.Add(ci.ArgAt<string>(0));
                 return Task.CompletedTask;
             });

    private static ProbeRequest Touch(double distance = 10, double feed = 50) =>
        new(ProbeDirection.ZMinus, distance, feed);

    private async Task<ProbeResult> RunAsync(ProbeRequest? request = null, CancellationToken ct = default) =>
        await new ProbeRunner(_controller).RunAsync(request ?? Touch(), ct);

    [Fact]
    public async Task AProbe_SendsTheRelativeLineAndPutsTheDistanceModeBack()
    {
        _controller.When(g => g.SendLineAsync("G91 G38.2 Z-10 F50", Arg.Any<CancellationToken>()))
             .Do(_ => _controller.ProbeCompleted += Raise.Event<EventHandler<string>>(_controller, "[PRB:0.000,0.000,-4.000:1]"));

        ProbeResult result = await RunAsync();

        result.Success.Should().BeTrue();
        result.Position.Z.Should().Be(-4d, "the probe reports where it stopped, not where it was aimed");

        _sent.Should().Equal("G91 G38.2 Z-10 F50", "G90");
    }

    [Fact]
    public async Task AProbeThatNeverTouches_EndsOnTheAlarm()
    {
        _controller.When(g => g.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
             .Do(ci =>
             {
                 if (ci.ArgAt<string>(0).Contains("G38"))
                     _controller.AlarmReceived += Raise.Event<EventHandler<int>>(_controller, 5);
             });

        (await RunAsync()).Outcome.Should().Be(ProbeOutcome.NoContact);
    }

    [Fact]
    public async Task AProbeOnATrippedProbe_EndsOnTheInitialAlarm()
    {
        _controller.When(g => g.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
             .Do(ci =>
             {
                 if (ci.ArgAt<string>(0).Contains("G38"))
                     _controller.AlarmReceived += Raise.Event<EventHandler<int>>(_controller, 4);
             });

        (await RunAsync()).Outcome.Should().Be(ProbeOutcome.AlreadyTripped);
    }

    [Fact]
    public async Task ARefusedProbe_EndsOnTheError()
    {
        // Locked out (an alarm, or a job in flight): the controller answers error:9 instead of probing.
        _controller.When(g => g.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
             .Do(ci =>
             {
                 if (ci.ArgAt<string>(0).Contains("G38"))
                     _controller.ErrorReceived += Raise.Event<EventHandler<int>>(_controller, 9);
             });

        ProbeResult result = await RunAsync();

        result.Outcome.Should().Be(ProbeOutcome.Rejected);
        result.Detail.Should().Be("error:9");
    }

    [Fact]
    public async Task AReset_MidProbe_EndsTheWait()
    {
        _controller.When(g => g.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
             .Do(ci =>
             {
                 if (ci.ArgAt<string>(0).Contains("G38"))
                     _controller.ResetReceived += Raise.Event<EventHandler>(_controller, EventArgs.Empty);
             });

        (await RunAsync()).Outcome.Should().Be(ProbeOutcome.Aborted);
    }

    [Fact]
    public async Task ACancelledProbe_ComesBackAtOnce()
    {
        // The controller says nothing at all (the operator pressed stop, or the cable is out). The wait
        // is bounded, and cancelling has to end it now rather than after the timeout.
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        ProbeResult result = await RunAsync(ct: cts.Token);

        result.Outcome.Should().Be(ProbeOutcome.Aborted);
        result.Detail.Should().Be("cancelled");
    }

    [Fact]
    public async Task AProbeWithNoTravel_IsRefusedWithoutSendingAnything()
    {
        ProbeResult result = await RunAsync(new ProbeRequest(ProbeDirection.ZMinus, 0, 50));

        result.Outcome.Should().Be(ProbeOutcome.Aborted);
        _sent.Should().BeEmpty("nothing goes to the controller that cannot be carried out");
    }

    [Fact]
    public async Task AProbe_DoesNotListenToWhatTheLinkSaysAfterwards()
    {
        _controller.When(g => g.SendLineAsync("G91 G38.2 Z-10 F50", Arg.Any<CancellationToken>()))
             .Do(_ => _controller.ProbeCompleted += Raise.Event<EventHandler<string>>(_controller, "[PRB:0.000,0.000,-4.000:1]"));

        (await RunAsync()).Success.Should().BeTrue();

        // A program probing by itself an hour later must not reach this panel's last run.
        _controller.ProbeCompleted += Raise.Event<EventHandler<string>>(_controller, "[PRB:9.000,9.000,9.000:1]");
    }
}
