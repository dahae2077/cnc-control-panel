using FluentAssertions;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Services;
using NSubstitute;
using Xunit;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// A controller that stops answering must be visible in the UI — and it must be reported on the UI
/// thread. The operator then sees "no response" instead of an app that looks dead (see ILinkWatchdog).
/// </summary>
public class JobControllerSilenceTests
{
    [Fact]
    public void SilenceIsShownAndClearedWhenTheControllerAnswers()
    {
        var runner = Substitute.For<IJobRunner>();
        using var viewModel = new JobViewModel(runner, Substitute.For<IControllerProtocol>());

        runner.ControllerSilence += Raise.Event<EventHandler<int>>(runner, 12);

        viewModel.IsControllerSilent.Should().BeTrue();
        viewModel.ControllerSilentSeconds.Should().Be(12);
        viewModel.ControllerSilenceText.Should().Contain("12");

        // The controller answered again: the warning has to go away.
        runner.ControllerSilence += Raise.Event<EventHandler<int>>(runner, 0);

        viewModel.IsControllerSilent.Should().BeFalse();
    }

    [Fact]
    public void SilenceIsMarshalledToTheUiThread()
    {
        var runner = Substitute.For<IJobRunner>();
        Action? posted = null;
        var dispatcher = Substitute.For<IUiDispatcher>();
        dispatcher.Post(Arg.Do<Action>(action => posted = action));

        using var viewModel = new JobViewModel(
            runner, Substitute.For<IControllerProtocol>(), dispatcher: dispatcher);

        runner.ControllerSilence += Raise.Event<EventHandler<int>>(runner, 7);

        // The watchdog reports from a timer thread: nothing may touch bound state before the post runs.
        viewModel.IsControllerSilent.Should().BeFalse("the report has to go through the dispatcher");

        posted.Should().NotBeNull();
        posted!();

        viewModel.IsControllerSilent.Should().BeTrue();
        viewModel.ControllerSilentSeconds.Should().Be(7);
    }

    [Fact]
    public void DisposingStopsListening()
    {
        var runner = Substitute.For<IJobRunner>();
        var viewModel = new JobViewModel(runner, Substitute.For<IControllerProtocol>());

        viewModel.Dispose();

        runner.ControllerSilence += Raise.Event<EventHandler<int>>(runner, 30);

        viewModel.IsControllerSilent.Should().BeFalse();
    }
}
