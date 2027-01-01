using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Mdi;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// E2E tests for MDIViewModel: command entry, send, response collection.
/// </summary>
public class MDIViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _mockStream;

    public MDIViewModelTests()
    {
        _mockStream = new MockCommunicationStream { AutoRespond = true };

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_mockStream)
            .AddSingleton<IControllerProtocol, GrblProtocol>()
            .AddSingleton<IControllerSettings>(provider => provider.GetRequiredService<IControllerProtocol>())
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<MDIViewModel>()
            .BuildServiceProvider();
    }

    [Fact]
    public void MDIViewModel_InitialState_EmptyText()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        vm.MdiText.Should().BeEmpty();
        vm.IsSending.Should().BeFalse();
        vm.ResponseHistory.Should().BeEmpty();
    }

    [Fact]
    public void MDIViewModel_MdiText_SetAndClear()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        vm.MdiText = "G0 X10 Y20";
        vm.MdiText.Should().Be("G0 X10 Y20");
    }

    [Fact]
    public async Task MDIViewModel_SendMDI_AddsToHistory()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();

        await Send(vm, "G0 X10");

        vm.ResponseHistory.Should().Contain(r => r.Contains("G0 X10"));
        vm.MdiText.Should().BeEmpty(); // cleared after send
    }

    // -- Command line: recall and completion -----------

    [Fact]
    public async Task MDIViewModel_History_WalksBackAndForwardThroughSentCommands()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await Send(vm, "G0 X10");
        await Send(vm, "G4 P1");

        vm.MdiText = "half typed";
        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("G4 P1", "the first ↑ recalls the newest command");

        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("G0 X10");

        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("G0 X10", "the oldest command is the end of the history");

        vm.RecallNextCommand.Execute(null);
        vm.MdiText.Should().Be("G4 P1");

        vm.RecallNextCommand.Execute(null);
        vm.MdiText.Should().Be("half typed", "walking past the newest brings the draft back");
    }

    [Fact]
    public void MDIViewModel_History_RecallingAnEmptyHistoryDoesNothing()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        vm.MdiText = "G0 X10";

        vm.RecallPreviousCommand.Execute(null);

        vm.MdiText.Should().Be("G0 X10");
    }

    /// <summary>Sending the same command again — jogging by MDI, say — is not history worth keeping.</summary>
    [Fact]
    public async Task MDIViewModel_History_IgnoresARepeatedCommand()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await Send(vm, "G0 X10");
        await Send(vm, "G0 X10");
        await Send(vm, "G4 P1");

        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("G4 P1");

        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("G0 X10");

        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("G0 X10", "the repeat did not become a second entry");
    }

    [Fact]
    public async Task MDIViewModel_Suggestion_CompletesWhatIsTypedFromTheHistory()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await Send(vm, "G0 X10");
        await Send(vm, "G0 X10 Y20");

        vm.MdiText = "G0";
        vm.Suggestion.Should().Be("G0 X10 Y20", "the newest match wins");
        vm.HasSuggestion.Should().BeTrue();

        vm.MdiText = "g4";
        vm.HasSuggestion.Should().BeFalse("nothing in the history starts with that");
    }

    [Fact]
    public async Task MDIViewModel_Suggestion_IsEmpty_WhenThereIsNothingToAdd()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await Send(vm, "G0 X10");

        vm.MdiText = string.Empty;
        vm.HasSuggestion.Should().BeFalse("an empty box is not a completion request");

        vm.MdiText = "G0 X10";
        vm.HasSuggestion.Should().BeFalse("the text is already that command");

        vm.MdiText = "G0 X10 Y20";
        vm.HasSuggestion.Should().BeFalse("a longer text than the command is not completed");
    }

    [Fact]
    public async Task MDIViewModel_AcceptSuggestion_FillsTheBox()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await Send(vm, "G0 X10 Y20");
        vm.MdiText = "G0 X1";

        vm.AcceptSuggestionCommand.Execute(null);

        vm.MdiText.Should().Be("G0 X10 Y20");
        vm.HasSuggestion.Should().BeFalse("the hint has been taken");
    }

    [Fact]
    public void MDIViewModel_AcceptSuggestion_WithoutAHintLeavesTheText()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        vm.MdiText = "M3";

        vm.AcceptSuggestionCommand.Execute(null);

        vm.MdiText.Should().Be("M3");
    }

    /// <summary>Sends a command through the ViewModel; the mock answers each line on its own.</summary>
    private async Task Send(MDIViewModel vm, string command)
    {
        vm.MdiText = command;
        await vm.SendMDICommand.ExecuteAsync(null);
    }

    /// <summary>
    /// A multi-line block is sent line by line, and every line becomes recallable on its own —
    /// which is what lets a written-out sequence be replayed from ↑.
    /// </summary>
    [Fact]
    public async Task MDIViewModel_MultiLineText_SendsEveryLine()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();

        await Send(vm, "G0 X10\nG0 Y10\nM3");

        _mockStream.SentCommands.Should().Contain(["G0 X10", "G0 Y10", "M3"]);
        vm.ResponseHistory.Should().Contain(["> G0 X10", "> G0 Y10", "> M3"]);

        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("M3");

        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("G0 Y10");
    }

    [Fact]
    public async Task MDIViewModel_History_OnlyRemembersSuccessfulCommands()
    {
        var controller = NSubstitute.Substitute.For<IControllerProtocol>();
        controller.SendAndWaitAsync("G0 X10", Arg.Any<CancellationToken>()).Returns("ok");
        controller.SendAndWaitAsync("G999", Arg.Any<CancellationToken>()).Returns("error:20");
        controller.SendAndWaitAsync("G1 X5", Arg.Any<CancellationToken>()).Returns("ALARM:1");

        var vm = new MDIViewModel(controller);

        await Send(vm, "G0 X10");
        await Send(vm, "G999");
        await Send(vm, "G1 X5");

        vm.CommandHistory.Should().Equal("G0 X10");
        vm.HasCommandHistory.Should().BeTrue();

        vm.RecallPreviousCommand.Execute(null);
        vm.MdiText.Should().Be("G0 X10");
    }

    [Fact]
    public async Task MDIViewModel_CommandHistory_IsNewestFirst_Deduplicated_AndSelectable()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();

        await Send(vm, "G0X10");
        await Send(vm, "M3S1000");
        await Send(vm, "G0 X10");

        vm.CommandHistory.Should().Equal("G0 X10", "M3 S1000");
        vm.HasCommandHistory.Should().BeTrue();

        vm.ToggleHistoryCommand.Execute(null);
        vm.IsHistoryOpen.Should().BeTrue();

        vm.SelectHistoryCommandCommand.Execute("M3S1000");
        vm.MdiText.Should().Be("M3 S1000");
        vm.IsHistoryOpen.Should().BeFalse();
    }

    [Fact]
    public async Task MDIViewModel_SyntaxError_ShowsError_KeepsInput_AndClearsOnEdit()
    {
        var controller = NSubstitute.Substitute.For<IControllerProtocol>();
        controller.SendAndWaitAsync("G0 X10+10", Arg.Any<CancellationToken>()).Returns("error:2");

        var vm = new MDIViewModel(controller);
        await Send(vm, "G0 X10+10");

        vm.IsSending.Should().BeFalse();
        vm.HasError.Should().BeTrue();
        vm.LastErrorMessage.Should().Contain("error:2").And.Contain("Bad number format");
        vm.MdiText.Should().Be("G0 X10+10", "failed input stays in the box so the operator can fix it");
        vm.CommandHistory.Should().BeEmpty();

        vm.MdiText = "G0 X20";
        vm.HasError.Should().BeFalse("editing the command clears the previous error");
    }

    [Fact]
    public async Task MDIViewModel_NoResponse_ShowsError_AndKeepsInput()
    {
        var controller = NSubstitute.Substitute.For<IControllerProtocol>();
        controller.SendAndWaitAsync("G0 X10+10", Arg.Any<CancellationToken>()).Returns(string.Empty);

        var vm = new MDIViewModel(controller);
        await Send(vm, "G0 X10+10");

        vm.IsSending.Should().BeFalse();
        vm.HasError.Should().BeTrue();
        vm.LastErrorMessage.Should().NotBeNullOrWhiteSpace();
        vm.MdiText.Should().Be("G0 X10+10");
        vm.CommandHistory.Should().BeEmpty();
    }

    [Fact]
    public async Task MDIViewModel_MultiLine_StopsOnFirstError()
    {
        var controller = NSubstitute.Substitute.For<IControllerProtocol>();
        controller.SendAndWaitAsync("G0 X10+10", Arg.Any<CancellationToken>()).Returns("error:2");
        controller.SendAndWaitAsync("G0 Y10", Arg.Any<CancellationToken>()).Returns("ok");

        var vm = new MDIViewModel(controller);
        await Send(vm, "G0 X10+10\nG0 Y10");

        await controller.Received(1).SendAndWaitAsync("G0 X10+10", Arg.Any<CancellationToken>());
        await controller.DidNotReceive().SendAndWaitAsync("G0 Y10", Arg.Any<CancellationToken>());
        vm.HasError.Should().BeTrue();
        vm.IsSending.Should().BeFalse();
    }

    [Fact]
    public async Task StopMDI_WhileRunning_DeceleratesWithFeedHoldBeforeSoftReset()
    {
        var controller = Substitute.For<IControllerProtocol>();
        var vm = new MDIViewModel(controller);

        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            controller, new ControllerState { State = ControllerStatus.Run });

        Task stopTask = vm.StopMDICommand.ExecuteAsync(null);

        // Must send Feed Hold first, never an immediate Soft Reset while moving.
        await controller.Received(1).FeedHoldAsync(Arg.Any<CancellationToken>());
        await controller.DidNotReceive().SoftResetAsync(Arg.Any<CancellationToken>());

        // Hold:1 means still decelerating — still must NOT soft-reset.
        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            controller, new ControllerState { State = ControllerStatus.Hold, Substate = 1 });
        await Task.Delay(20);
        await controller.DidNotReceive().SoftResetAsync(Arg.Any<CancellationToken>());

        // A duplicate ESC/stop press during deceleration must be ignored.
        await vm.StopMDICommand.ExecuteAsync(null);
        await controller.DidNotReceive().SoftResetAsync(Arg.Any<CancellationToken>());

        // Hold:0 means completely stopped — now soft-resetting to Idle is safe (no ALARM:3).
        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            controller, new ControllerState { State = ControllerStatus.Hold, Substate = 0 });
        await stopTask;

        await controller.Received(1).SoftResetAsync(Arg.Any<CancellationToken>());
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
