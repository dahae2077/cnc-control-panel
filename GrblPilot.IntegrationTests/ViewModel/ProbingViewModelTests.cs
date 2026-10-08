using GrblPilot.Core.GCode;
using GrblPilot.Core.Probing;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Probing;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The probing panel, from the operator's press to the line on the link. What is pinned here is what the
/// panel sends (a relative probe with the numbers on screen), what it shows, and that a work zero can
/// only come from a probe that touched something.
/// </summary>
public class ProbingViewModelTests
{
    private readonly IProbeRunner _runner = Substitute.For<IProbeRunner>();
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();

    private ProbingViewModel Create() => new(_runner, _controller);

    /// <summary>A probe that touched at a machine position.</summary>
    private void ProbeTouches(double x = 0, double y = 0, double z = -4) =>
        _runner.RunAsync(Arg.Any<ProbeRequest>(), Arg.Any<CancellationToken>())
               .Returns(new ProbeResult(ProbeOutcome.Contact, new Point6D { X = x, Y = y, Z = z }));

    private void ProbeEndsWith(ProbeOutcome outcome) =>
        _runner.RunAsync(Arg.Any<ProbeRequest>(), Arg.Any<CancellationToken>())
               .Returns(new ProbeResult(outcome, new Point6D(), outcome.ToString()));

    // ── What goes to the controller ─────────────────────

    [Fact]
    public async Task AProbe_IsRunWithWhatIsOnScreen()
    {
        ProbeTouches();
        ProbingViewModel viewModel = Create();

        viewModel.Direction = "-X";
        viewModel.MaxDistance = 12.5;
        viewModel.FeedRate = 30;

        await viewModel.StartProbeCommand.ExecuteAsync(null);

        await _runner.Received(1).RunAsync(
            Arg.Is<ProbeRequest>(r => r.Direction == ProbeDirection.XMinus
                                      && r.Distance == 12.5
                                      && r.FeedRate == 30
                                      && r.Kind == ProbeKind.Toward),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AReleaseProbe_AsksForTheOtherGWord()
    {
        ProbeTouches();
        ProbingViewModel viewModel = Create();

        viewModel.SelectKindCommand.Execute("Away");
        viewModel.IsRelease.Should().BeTrue();
        viewModel.IsTouch.Should().BeFalse();

        await viewModel.StartProbeCommand.ExecuteAsync(null);

        await _runner.Received(1).RunAsync(
            Arg.Is<ProbeRequest>(r => r.Kind == ProbeKind.Away), Arg.Any<CancellationToken>());

        // And back: the two radios are one another's opposite, never both and never neither.
        viewModel.SelectKindCommand.Execute("Toward");
        viewModel.IsTouch.Should().BeTrue();
    }

    [Fact]
    public void ThePad_OnlyAcceptsTheSixDirectionsItHas()
    {
        ProbingViewModel viewModel = Create();

        viewModel.Direction.Should().Be("-Z", "a probe is set up on Z first");

        viewModel.SelectDirectionCommand.Execute("+X");
        viewModel.Direction.Should().Be("+X");

        viewModel.SelectDirectionCommand.Execute("+A");
        viewModel.Direction.Should().Be("+X", "a code the pad cannot mean leaves the chooser alone");

        viewModel.SelectDirectionCommand.Execute(null);
        viewModel.Direction.Should().Be("+X");
    }

    [Fact]
    public async Task AProbeWithNoTravel_IsRefusedWithoutTouchingTheController()
    {
        ProbingViewModel viewModel = Create();
        viewModel.MaxDistance = 0;

        await viewModel.StartProbeCommand.ExecuteAsync(null);

        await _runner.DidNotReceive().RunAsync(Arg.Any<ProbeRequest>(), Arg.Any<CancellationToken>());
        viewModel.HasResult.Should().BeTrue();
        viewModel.IsSuccess.Should().BeFalse();
    }

    // ── What the panel shows ────────────────────────────

    [Fact]
    public async Task AProbeThatTouched_ShowsWhereItStopped()
    {
        ProbeTouches(z: -4.25);
        ProbingViewModel viewModel = Create();

        await viewModel.StartProbeCommand.ExecuteAsync(null);

        viewModel.IsSuccess.Should().BeTrue();
        viewModel.CanSetZero.Should().BeTrue();
        viewModel.ResultText.Should().Contain("-4.250", "the probed point is what the operator checks");
        viewModel.IsProbing.Should().BeFalse();
    }

    [Theory]
    [InlineData(ProbeOutcome.NoContact)]
    [InlineData(ProbeOutcome.AlreadyTripped)]
    [InlineData(ProbeOutcome.Rejected)]
    [InlineData(ProbeOutcome.Aborted)]
    public async Task AProbeThatDidNotTouch_SaysSoAndCannotSetAZero(ProbeOutcome outcome)
    {
        ProbeEndsWith(outcome);
        ProbingViewModel viewModel = Create();

        await viewModel.StartProbeCommand.ExecuteAsync(null);

        viewModel.HasResult.Should().BeTrue();
        viewModel.IsSuccess.Should().BeFalse();
        viewModel.ResultText.Should().NotBeEmpty();
        viewModel.CanSetZero.Should().BeFalse("only a probe that touched a surface can become a work zero");

        viewModel.SetZeroCommand.CanExecute(null).Should().BeFalse();
    }

    // ── Setting the work zero ───────────────────────────

    [Fact]
    public async Task AWorkZero_IsSetOnTheProbedAxisFromTheOffsetTheOperatorTyped()
    {
        ProbeTouches(z: -4);
        ProbingViewModel viewModel = Create();

        viewModel.SelectDirectionCommand.Execute("-Z");
        viewModel.ProbeOffset = 10;          // a 10 mm touch plate under the tool

        await viewModel.StartProbeCommand.ExecuteAsync(null);
        await viewModel.SetZeroCommand.ExecuteAsync(null);

        await _controller.Received(1).SendLineAsync("G10 L20 P0 Z10", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ANonZeroReading_IsWrittenAsItWasTyped()
    {
        ProbeTouches(x: 1);
        ProbingViewModel viewModel = Create();

        viewModel.SelectDirectionCommand.Execute("+X");
        viewModel.ProbeOffset = 2.5;         // a 5 mm stylus, centred on the face

        await viewModel.StartProbeCommand.ExecuteAsync(null);
        await viewModel.SetZeroCommand.ExecuteAsync(null);

        await _controller.Received(1).SendLineAsync("G10 L20 P0 X2.5", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AWorkZero_WithoutAProbeBehindIt_DoesNothing()
    {
        ProbingViewModel viewModel = Create();

        viewModel.SetZeroCommand.CanExecute(null).Should().BeFalse();
        await viewModel.SetZeroCommand.ExecuteAsync(null);

        await _controller.DidNotReceive().SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    // ── Stopping it ─────────────────────────────────────

    [Fact]
    public async Task StoppingAProbe_CancelsTheMoveAndEndsTheWait()
    {
        var stopped = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _runner.RunAsync(Arg.Any<ProbeRequest>(), Arg.Any<CancellationToken>())
               .Returns(async call =>
               {
                   try
                   {
                       await Task.Delay(Timeout.Infinite, call.ArgAt<CancellationToken>(1));
                   }
                   catch (OperationCanceledException)
                   {
                       stopped.TrySetResult(true);
                   }

                   return ProbeResult.Aborted("cancelled");
               });

        ProbingViewModel viewModel = Create();

        Task probe = viewModel.StartProbeCommand.ExecuteAsync(null);
        await WaitFor(() => viewModel.IsProbing);

        viewModel.CancelProbeCommand.CanExecute(null).Should().BeTrue();
        await viewModel.CancelProbeCommand.ExecuteAsync(null);
        await probe;

        await _controller.Received(1).JogCancelAsync(Arg.Any<CancellationToken>());
        (await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();
        viewModel.IsProbing.Should().BeFalse();
        viewModel.IsSuccess.Should().BeFalse();
        viewModel.CanSetZero.Should().BeFalse();
    }

    [Fact]
    public void Stopping_IsOnlyOfferedWhileAProbeIsRunning()
    {
        ProbingViewModel viewModel = Create();

        viewModel.CancelProbeCommand.CanExecute(null).Should().BeFalse();
    }

    /// <summary>Waits for a state the probe reaches on another thread, without blocking the test's.</summary>
    private static async Task WaitFor(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 200 && !condition(); attempt++)
            await Task.Delay(10);
    }
}
