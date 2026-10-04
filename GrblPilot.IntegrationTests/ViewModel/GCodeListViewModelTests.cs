using GrblPilot.Avalonia.App.Extensions;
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
        _provider = new ServiceCollection()
            .AddGrblPilotAvaloniaApp()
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
