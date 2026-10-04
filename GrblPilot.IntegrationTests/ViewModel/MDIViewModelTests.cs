using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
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
            .AddSingleton<IGrblProtocol, GrblProtocol>()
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

    [Fact]
    public async Task MDIViewModel_CycleStart_SendsCommand()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await vm.CycleStartCommand.ExecuteAsync(null);
        _mockStream.SentCommands.Should().Contain("0x81"); // CMD_CYCLE_START = 0x81
    }

    [Fact]
    public async Task MDIViewModel_FeedHold_SendsCommand()
    {
        var vm = _services.GetRequiredService<MDIViewModel>();
        await vm.FeedHoldCommand.ExecuteAsync(null);
        _mockStream.SentCommands.Should().Contain("0x82"); // CMD_FEED_HOLD = 0x82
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

    public void Dispose()
    {
        _services.Dispose();
    }
}
