using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GrblPilot.Avalonia.App.Extensions;
using GrblPilot.Avalonia.App.Features.Job;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.UI;

/// <summary>
/// The program listing follows the line the controller is on: pressing cycle start scrolls the
/// listing to the running line and keeps it in view. The scrolling itself is a view concern; the
/// ViewModel only says which line is current and whether a job is running.
/// </summary>
/// <remarks>
/// The grid virtualizes its rows, so "the running line is in view" is observed the way the operator
/// sees it: that row's container exists.
/// </remarks>
public class GCodeListFollowTests : IDisposable
{
    private const int ProgramLines = 500;
    private const int FarLine = ProgramLines - 10;

    private readonly ServiceProvider _provider;

    public GCodeListFollowTests() =>
        _provider = new ServiceCollection().AddGrblPilotAvaloniaApp().BuildServiceProvider();

    public void Dispose() => _provider.Dispose();

    private (Window Host, GCodeListViewModel ViewModel, DataGrid Grid, IJobRunner Jobs) ShowView()
    {
        IJobRunner jobs = Substitute.For<IJobRunner>();

        var viewModel = new GCodeListViewModel(
            Substitute.For<IGrblProtocol>(),
            jobs,
            _provider.GetRequiredService<GCodeStreamer>(),
            Substitute.For<IMessageBoxService>(),
            new ImmediateUiDispatcher());

        viewModel.LoadBlocks(Enumerable.Range(1, ProgramLines)
            .Select(line => new GCodeBlock { LineNum = (uint)line, Data = $"G1 X{line} F300" }));

        var host = new Window
        {
            Content = new GCodeListView { DataContext = viewModel },
            Width = 700,
            Height = 300,
        };
        host.Show();
        Pump();

        DataGrid grid = host.GetVisualDescendants().OfType<DataGrid>().Single();

        return (host, viewModel, grid, jobs);
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>True when that block's row exists on screen (the grid builds rows on demand).</summary>
    private static bool RowIsShown(DataGrid grid, GCodeBlock block) =>
        grid.GetVisualDescendants().OfType<DataGridRow>()
            .Any(row => ReferenceEquals(row.DataContext, block));

    private static void RaiseLine(IJobRunner jobs, int line) =>
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, line);

    private static void RaiseState(IJobRunner jobs, JobState state) =>
        jobs.StateChanged += Raise.Event<EventHandler<JobState>>(jobs, state);

    private static void PressOn(DataGrid grid) =>
        grid.RaiseEvent(new PointerPressedEventArgs(
            grid,
            new Pointer(1, PointerType.Mouse, true),
            grid,
            new Point(10, 10),
            0,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton,
                PointerUpdateKind.LeftButtonPressed),
            KeyModifiers.None));

    // ── ViewModel ───────────────────────────────────────

    [AvaloniaFact]
    public void LineCompleted_NamesTheBlockTheControllerJustFinished()
    {
        (_, GCodeListViewModel viewModel, _, IJobRunner jobs) = ShowView();

        RaiseLine(jobs, 12);

        viewModel.ExecutingBlock.Should().BeSameAs(viewModel.Blocks[11], "line numbers are 1-based");
    }

    [AvaloniaFact]
    public void StateChanged_ReportsWhetherAJobIsRunning()
    {
        (_, GCodeListViewModel viewModel, _, IJobRunner jobs) = ShowView();

        viewModel.IsJobRunning.Should().BeFalse("nothing is running yet");

        RaiseState(jobs, JobState.Running);
        viewModel.IsJobRunning.Should().BeTrue();

        RaiseState(jobs, JobState.Idle);
        viewModel.IsJobRunning.Should().BeFalse();
    }

    // ── View: following ─────────────────────────────────

    [AvaloniaFact]
    public void TheListing_ShowsTheRunningLine_WhileTheJobRuns()
    {
        (_, GCodeListViewModel viewModel, DataGrid grid, IJobRunner jobs) = ShowView();

        GCodeBlock far = viewModel.Blocks[FarLine - 1];
        RowIsShown(grid, far).Should().BeFalse("a line that far down is off screen to start with");

        // Pressing cycle start is what asks for the follow.
        RaiseState(jobs, JobState.Running);
        RaiseLine(jobs, FarLine);
        Pump();

        RowIsShown(grid, far).Should().BeTrue("the line the controller is on has to be brought into view");
    }

    [AvaloniaFact]
    public void APointerPressOnTheGrid_StopsTheFollow()
    {
        (_, GCodeListViewModel viewModel, DataGrid grid, IJobRunner jobs) = ShowView();

        RaiseState(jobs, JobState.Running);
        RaiseLine(jobs, FarLine);
        Pump();
        RowIsShown(grid, viewModel.Blocks[FarLine - 1]).Should().BeTrue("the first line is followed");

        // The operator takes hold of the grid: reading ahead must not be interrupted.
        PressOn(grid);

        GCodeBlock next = viewModel.Blocks[FarLine + 4];
        RowIsShown(grid, next).Should().BeFalse("the row is off screen");

        RaiseLine(jobs, FarLine + 5);
        Pump();

        RowIsShown(grid, next).Should().BeFalse("the follow ended when the operator took over");
        viewModel.IsJobRunning.Should().BeTrue("the job is still running; only the follow stopped");
    }

    [AvaloniaFact]
    public void WhenTheJobStops_TheFollowEnds()
    {
        (_, GCodeListViewModel viewModel, DataGrid grid, IJobRunner jobs) = ShowView();

        RaiseState(jobs, JobState.Running);
        RaiseLine(jobs, FarLine);
        Pump();
        RowIsShown(grid, viewModel.Blocks[FarLine - 1]).Should().BeTrue("the first line is followed");

        RaiseState(jobs, JobState.Idle);

        GCodeBlock next = viewModel.Blocks[FarLine + 4];
        RaiseLine(jobs, FarLine + 5);
        Pump();

        RowIsShown(grid, next).Should().BeFalse("an idle controller has no line to follow");
    }

    [AvaloniaFact]
    public void CycleStart_ArmsTheFollowAgain_AfterTheOperatorTookOver()
    {
        (_, GCodeListViewModel viewModel, DataGrid grid, IJobRunner jobs) = ShowView();

        RaiseState(jobs, JobState.Running);
        PressOn(grid);
        RaiseState(jobs, JobState.Idle);

        RaiseState(jobs, JobState.Running);   // cycle start
        RaiseLine(jobs, FarLine);
        Pump();

        RowIsShown(grid, viewModel.Blocks[FarLine - 1]).Should().BeTrue(
            "a new run follows the running line again");
    }
}
