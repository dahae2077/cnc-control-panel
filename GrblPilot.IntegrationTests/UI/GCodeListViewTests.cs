using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Avalonia.App.Features.Job;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Job;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The program listing is a DataGrid. Its column bindings target the row item, so they sit
/// outside the compiled-binding scope of the view. These tests prove the rows are rendered
/// from <see cref="GCodeListViewModel.Blocks"/>, that the list commands are reachable from
/// the context menu, and that the multi-selection reaches the ViewModel.
/// </summary>
public class GCodeListViewTests : IDisposable
{
    private readonly ServiceProvider _provider;

    public GCodeListViewTests()
    {
        _provider = new ServiceCollection().AddGrblPilotAvaloniaApp().BuildServiceProvider();
    }

    public void Dispose() => _provider.Dispose();

    private (Window Host, GCodeListViewModel ViewModel, DataGrid Grid) ShowView()
    {
        var viewModel = _provider.GetRequiredService<GCodeListViewModel>();
        viewModel.LoadBlocks(
        [
            new GCodeBlock { LineNum = 1, Data = "G0 X0 Y0" },
            new GCodeBlock { LineNum = 2, Data = "G1 Z-1 F100" },
            new GCodeBlock { LineNum = 3, Data = "G1 X10" },
        ]);

        var host = new Window
        {
            Content = new GCodeListView { DataContext = viewModel },
            Width = 700,
            Height = 400,
        };
        host.Show();
        Dispatcher.UIThread.RunJobs();

        var grid = host.GetVisualDescendants().OfType<DataGrid>().Single();
        return (host, viewModel, grid);
    }

    [AvaloniaFact]
    public void DataGrid_Renders_Loaded_Blocks()
    {
        var (host, _, _) = ShowView();

        var texts = host.GetVisualDescendants()
            .OfType<TextBlock>()
            .Select(t => t.Text)
            .OfType<string>()
            .ToList();

        texts.Should().Contain("Line", "the DataGrid must render its column headers");
        texts.Should().Contain("G0 X0 Y0", "row values must be rendered from the bound item");
        texts.Should().Contain("G1 Z-1 F100");
    }

    [AvaloniaFact]
    public void ContextMenu_Items_AreBoundToTheViewModelCommands()
    {
        var (_, viewModel, grid) = ShowView();

        grid.ContextMenu.Should().NotBeNull("the list commands must be reachable from the UI");

        var items = grid.ContextMenu!.Items.OfType<MenuItem>().ToList();
        items.Should().HaveCount(4, "send / start from here / copy to MDI / toggle breakpoint");

        items.Select(item => item.Command).Should().NotContainNulls();
        items[0].Command.Should().BeSameAs(viewModel.SendToControllerCommand);
        items[1].Command.Should().BeSameAs(viewModel.StartFromHereCommand);
        items[2].Command.Should().BeSameAs(viewModel.CopyToMDICommand);
        items[3].Command.Should().BeSameAs(viewModel.ToggleBreakCommand);
    }

    [AvaloniaFact]
    public void SelectingSeveralRows_ReachesTheViewModel()
    {
        var (_, viewModel, grid) = ShowView();

        grid.SelectedItems!.Add(viewModel.Blocks[0]);
        grid.SelectedItems.Add(viewModel.Blocks[2]);

        viewModel.SelectedBlocks.Should().NotBeNull(
            "DataGrid.SelectedItems must be bound, otherwise multi-line commands only ever see one line");
        viewModel.SelectedBlocks!.Count.Should().Be(2);
        viewModel.MultipleSelected.Should().BeTrue();
    }

    [AvaloniaFact]
    public void ToggleBreakCommand_MarksTheSelectedBlock()
    {
        var (_, viewModel, grid) = ShowView();
        grid.SelectedItems!.Add(viewModel.Blocks[0]);

        viewModel.ToggleBreakCommand.Execute(null);

        viewModel.Blocks[0].BreakAt.Should().BeTrue();
    }
}
