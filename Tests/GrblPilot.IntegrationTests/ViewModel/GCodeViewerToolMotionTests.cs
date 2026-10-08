using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;
using GrblPilot.UI.Features.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The viewer follows the machine: the progress highlight is how far the reported coordinates have
/// got along the path, and the marker is moved to each reported position. Acknowledged lines do
/// nothing — a controller acknowledges a block when it takes it into its planner, which on a short
/// program is the whole program at once, and a viewer driven by that runs ahead of the axes.
/// </summary>
public class GCodeViewerToolMotionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static GCodeViewerViewModel CreateViewModel(out IJobRunner jobs, out IControllerProtocol controller)
    {
        jobs = Substitute.For<IJobRunner>();
        controller = Substitute.For<IControllerProtocol>();

        var loader = new ViewerProgramLoader(
            new GCodeProgramCompiler(
                () => new GCodeParser(new NGCExpr(new MachineStateView(new MachineState(), new WorkOffsetSource())))),
            new GCodeGeometryBuilder(() => new GCodeEmulator(), new WorkOffsetSource(),
                new MachineState(), new NullToolLengthSource()));

        return new GCodeViewerViewModel(loader, jobs, controller, Substitute.For<IMachineState>(),
            new ImmediateUiDispatcher(), new GCodeViewerConfig(), new NullClipboardService());
    }

    private static void Report(IControllerProtocol controller, double x, double y, double z)
    {
        var report = new ControllerState { MachinePosition = new Point6D { X = x, Y = y, Z = z } };
        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(controller, report);
    }

    private static bool WaitFor(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && watch.Elapsed < Timeout)
            Thread.Sleep(20);

        return condition();
    }

    [Fact]
    public void TheHighlightFollowsTheMachineCoordinates()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _, out IControllerProtocol controller);

        // Three 10 mm moves: 0→10, 10→20, 20→30.
        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X10 F600", "G1 X20", "G1 X30"]);
        viewModel.SegmentCount.Should().Be(3);
        viewModel.ExecutedSegmentCount.Should().Be(0);

        Report(controller, 5d, 0d, 0d);
        viewModel.ExecutedSegmentCount.Should().Be(0, "the first move is under way, not done");

        Report(controller, 10d, 0d, 0d);
        viewModel.ExecutedSegmentCount.Should().Be(1);

        Report(controller, 30d, 0d, 0d);
        viewModel.ExecutedSegmentCount.Should().Be(3, "the machine has reached the end of the path");
    }

    [Fact]
    public void AnAcknowledgedLineDoesNotMoveTheHighlight()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out _);

        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X10 F600", "G1 X20", "G1 X30"]);

        // The controller took every line into its planner - but it has not moved yet.
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 3);
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 4);

        viewModel.ExecutedSegmentCount.Should().Be(0,
            "an acknowledged line says nothing about where the machine is");
    }

    [Fact]
    public void TheMarkerTravelsToTheReportedPosition_AndNeverPastIt()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _, out IControllerProtocol controller);

        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600"]);
        Report(controller, 100d, 0d, 0d);

        WaitFor(() => viewModel.ToolMarker.X > 0d).Should().BeTrue(
            "the marker is moving towards the reported position");

        viewModel.ToolMarker.X.Should().BeLessThanOrEqualTo(100d, "it cannot run ahead of the machine");

        WaitFor(() => viewModel.ToolMarker.X == 100d).Should().BeTrue(
            "the marker arrives at the position the controller reported");
    }

    [Fact]
    public void WithoutAProgram_TheMarkerStillFollowsTheMachine()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _, out IControllerProtocol controller);

        Report(controller, 5d, 6d, 7d);

        WaitFor(() => viewModel.ToolMarker.X == 5d).Should().BeTrue("a jog moves the tool as well");

        viewModel.ToolMarker.Y.Should().Be(6d);
        viewModel.ToolMarker.Z.Should().Be(7d);
    }

    [Fact]
    public void UnloadingTheProgram_StopsFollowingAndKeepsTheReportedPosition()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _, out IControllerProtocol controller);

        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600"]);
        Report(controller, 100d, 0d, 0d);
        WaitFor(() => viewModel.ToolMarker.X > 0d).Should().BeTrue("the marker is following the machine");

        viewModel.ClearCommand.Execute(null);

        viewModel.ToolMarker.X.Should().Be(100d, "a new program starts from what the machine reported");
        viewModel.SegmentCount.Should().Be(0);
        viewModel.ExecutedSegmentCount.Should().Be(0);
    }

    /// <summary>
    /// The view draws the path coarsely while the marker is moving (see
    /// <c>ToolpathCanvas.IsPathStrided</c>). A full redraw of a big toolpath costs tens of
    /// milliseconds, and the marker is redrawn as it travels: drawing the whole path on each step
    /// left the UI thread unable to answer anyone - the app looked frozen and a jog could not be
    /// released.
    /// </summary>
    [Fact]
    public void WhileTheMarkerFollowsTheMachine_TheViewIsToldToDrawCoarsely()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _, out IControllerProtocol controller);

        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600"]);

        viewModel.IsToolMoving.Should().BeFalse("the machine has not reported a new position yet");

        Report(controller, 100d, 0d, 0d);

        viewModel.IsToolMoving.Should().BeTrue("the marker is moving, so the path is drawn coarsely");

        WaitFor(() => !viewModel.IsToolMoving).Should().BeTrue(
            "the complete path comes back once the marker has arrived");
    }

    [Fact]
    public void AReportThatDoesNotMoveTheMachine_DoesNotStartAFollow()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out _, out IControllerProtocol controller);

        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600"]);
        Report(controller, 100d, 0d, 0d);
        WaitFor(() => !viewModel.IsToolMoving).Should().BeTrue();

        // The machine is standing still and keeps reporting the same position (every 250 ms in the
        // app): the path must go back to being drawn in full, not stay strided for ever.
        Report(controller, 100d, 0d, 0d);
        Report(controller, 100d, 0d, 0d);

        viewModel.IsToolMoving.Should().BeFalse();
    }

    [Fact]
    public void TheMachineLine_FollowsTheMachine_NotTheAcknowledgedLines()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IControllerProtocol controller);

        // Lines: 1 G21, 2 G90, 3 G1 X10, 4 G1 X20, 5 G1 X30.
        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X10 F600", "G1 X20", "G1 X30"]);

        viewModel.MachineLine.Should().Be(0, "nothing has been sent yet");

        jobs.StateChanged += Raise.Event<EventHandler<JobState>>(jobs, JobState.Running);

        // The tool is cutting the first move, which is line 3: everything before it is behind the
        // machine, which is what the program listing colours itself by.
        Report(controller, 5d, 0d, 0d);
        viewModel.MachineLine.Should().Be(3);

        // The controller acknowledges lines a whole buffer ahead — the machine line does not follow it.
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 5);
        viewModel.MachineLine.Should().Be(3, "an acknowledged line is not where the machine is");

        Report(controller, 30d, 0d, 0d);
        viewModel.MachineLine.Should().Be(6, "the machine reached the end of the path: past the last move");
    }

    [Fact]
    public void TheMachineLine_KeepsTheLastLineWhenTheMachineLeavesThePath()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IControllerProtocol controller);

        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X10 F600", "G1 X20"]);
        jobs.StateChanged += Raise.Event<EventHandler<JobState>>(jobs, JobState.Running);

        Report(controller, 15d, 0d, 0d);
        viewModel.MachineLine.Should().Be(4, "the second move (line 4) is under the tool");

        // The operator jogged away: the listing must not jump back to "nothing has run".
        Report(controller, 15d, 50d, 0d);
        viewModel.MachineLine.Should().Be(4);
    }
}
