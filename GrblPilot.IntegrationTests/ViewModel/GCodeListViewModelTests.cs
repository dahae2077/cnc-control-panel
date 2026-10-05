using GrblPilot.UI.Extensions;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Job;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Job;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// "Start from here" must not run the machine without an answer. The confirmation used to
/// be skipped entirely when no callback was configured.
/// </summary>
public class GCodeListViewModelTests : IDisposable
{
    private readonly ServiceProvider _provider;
    private readonly IMessageBoxService _messageBox = Substitute.For<IMessageBoxService>();
    private readonly IJobRunner _jobRunner = Substitute.For<IJobRunner>();

    public GCodeListViewModelTests()
    {
        _provider = SharedComposition.Create()
            .AddSingleton(_messageBox)
            .AddSingleton(_jobRunner)
            .BuildServiceProvider();
    }

    private GCodeListViewModel CreateViewModelWithSelection()
    {
        var viewModel = _provider.GetRequiredService<GCodeListViewModel>();
        viewModel.LoadBlocks(
        [
            new GCodeBlock { LineNum = 1, Data = "G0 X0 Y0" },
            new GCodeBlock { LineNum = 2, Data = "G1 Z-1 F100" },
        ]);
        viewModel.SelectedBlock = viewModel.Blocks[1];
        return viewModel;
    }

    [Fact]
    public async Task StartFromHere_Declined_Does_Not_Run_The_Job()
    {
        _messageBox.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(false);
        var viewModel = CreateViewModelWithSelection();

        await viewModel.StartFromHereCommand.ExecuteAsync(null);

        await _jobRunner.DidNotReceive().StartAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartFromHere_Confirmed_Runs_From_The_Selected_Line()
    {
        _messageBox.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
        var viewModel = CreateViewModelWithSelection();

        await viewModel.StartFromHereCommand.ExecuteAsync(null);

        await _jobRunner.Received(1).StartAsync(2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartFromHere_No_Selection_Reports_The_Problem()
    {
        var viewModel = CreateViewModelWithSelection();
        viewModel.SelectedBlock = null;

        await viewModel.StartFromHereCommand.ExecuteAsync(null);

        _messageBox.Received(1).ShowError(Arg.Any<string>(), Arg.Any<string>());
        await _jobRunner.DidNotReceive().StartAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// The listing colours itself by one shared value: the line the machine has reached, which the
    /// shell relays from the viewer (it works the line out of the coordinates the controller reports).
    /// The acknowledged lines are not it — they lead the axes by a planner buffer — and a freshly
    /// loaded program must not look half-executed.
    /// </summary>
    [Fact]
    public void TheExecutedLine_IsShownFromTheMachine_AndResetsWhenTheProgramChanges()
    {
        var viewModel = _provider.GetRequiredService<GCodeListViewModel>();
        _jobRunner.Lines.Returns(new List<string> { "G21", "G0 X0", "G1 X5", "M2" });
        _jobRunner.TotalLines.Returns(4);

        _jobRunner.FileChanged += Raise.Event<EventHandler>(_jobRunner, EventArgs.Empty);
        viewModel.ExecutedLine.Should().Be(0, "nothing has run yet");

        viewModel.ShowMachineLine(3);
        viewModel.ExecutedLine.Should().Be(3);
        viewModel.ExecutingBlock?.LineNum.Should().Be(3, "the block the view scrolls to is the same line");

        // The controller acknowledges a line: the listing does not move, because the machine has not.
        _jobRunner.LineCompleted += Raise.Event<EventHandler<int>>(_jobRunner, 4);
        viewModel.ExecutedLine.Should().Be(3, "the acknowledged line is not where the machine is");

        // A new program: the previous run's progress must not carry over.
        _jobRunner.FileChanged += Raise.Event<EventHandler>(_jobRunner, EventArgs.Empty);
        viewModel.ExecutedLine.Should().Be(0);
        viewModel.ExecutingBlock.Should().BeNull();
    }

    /// <summary>
    /// The listing mirrors the runner. It used to be filled only by the drag-and-drop path,
    /// so opening a file from the File menu left the program list empty.
    /// </summary>
    [Fact]
    public void FileChanged_Rebuilds_The_Listing_From_The_Runner()
    {
        var viewModel = _provider.GetRequiredService<GCodeListViewModel>();
        _jobRunner.Lines.Returns(new[] { "G0 X0 Y0", "(roughing)" });

        _jobRunner.FileChanged += Raise.Event<EventHandler>(_jobRunner, EventArgs.Empty);

        viewModel.Blocks.Should().HaveCount(2);
        viewModel.Blocks[0].LineNum.Should().Be(1);
        viewModel.Blocks[1].IsComment.Should().BeTrue();
    }

    [Fact]
    public void FileChanged_WithNoProgram_Clears_The_Listing()
    {
        var viewModel = _provider.GetRequiredService<GCodeListViewModel>();
        viewModel.LoadBlocks([new GCodeBlock { LineNum = 1, Data = "G0 X0" }]);
        _jobRunner.Lines.Returns(Array.Empty<string>());

        _jobRunner.FileChanged += Raise.Event<EventHandler>(_jobRunner, EventArgs.Empty);

        viewModel.Blocks.Should().BeEmpty();
    }

    public void Dispose() => _provider.Dispose();
}
