using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.UI.Services;
using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// A controller answers a move when it has taken the line, and reports its position only when the
/// move is over: on a long cut the tool marker would stand still for seconds at a time. These pin
/// the animation that fills that gap - the move that was sent is drawn travelling at the pace the
/// program's feed rate implies, and the next acknowledgement starts the next move.
/// </summary>
public class GCodeViewerToolMotionTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static GCodeViewerViewModel CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl)
    {
        jobs = Substitute.For<IJobRunner>();
        grbl = Substitute.For<IGrblProtocol>();

        var loader = new ViewerProgramLoader(
            () => new GCodeParser(new NGCExpr(new MachineStateView(new MachineState(), new WorkOffsetSource()))),
            new GCodeGeometryBuilder(() => new GCodeEmulator(), new WorkOffsetSource(),
                new MachineState()));

        return new GCodeViewerViewModel(loader, jobs, grbl, Substitute.For<IMachineState>(),
            new ImmediateUiDispatcher(), new GCodeViewerConfig());
    }

    private static void Report(IGrblProtocol grbl, double x, double y, double z)
    {
        var report = new GrblStateReport { MachinePosition = new Point6D { X = x, Y = y, Z = z } };
        grbl.StatusReportReceived += Raise.Event<EventHandler<GrblStateReport>>(grbl, report);
    }

    private static bool WaitFor(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && watch.Elapsed < Timeout)
            Thread.Sleep(20);

        return condition();
    }

    [Fact]
    public void WhileAMoveIsUnderWay_TheMarkerTravelsAlongIt()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl);

        // Two moves: 100 mm, then 500 mm at 600 mm/min (50 seconds, so there is time to watch).
        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600", "G1 X600 F600"]);
        viewModel.SegmentCount.Should().Be(2);

        // The controller reports the tool where the first move left it.
        Report(grbl, 100d, 0d, 0d);
        viewModel.ToolMarker.X.Should().Be(100d);

        // The first line is acknowledged: the second move is on its way to the controller.
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 3);

        WaitFor(() => viewModel.ToolMarker.X > 100d).Should().BeTrue(
            "the second move must be shown travelling, not standing still");

        viewModel.ToolMarker.X.Should().BeLessThan(600d, "the move is still running");
        viewModel.ToolMarker.X.Should().NotBe(100d);
    }

    [Fact]
    public void OnceTheMoveIsDone_TheReportedPositionTakesOverAgain()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl);

        // A whole move in one line: the animation is over the moment it starts.
        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X10 F6000"]);
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 2);

        Report(grbl, 10d, 0d, 0d);

        WaitFor(() => viewModel.ToolMarker.X == 10d).Should().BeTrue(
            "with no move of its own to animate, the marker follows the controller");
    }

    [Fact]
    public void WithoutAProgram_AMoveIsNotAnimated()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl);

        Report(grbl, 5d, 6d, 7d);
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 1);

        viewModel.ToolMarker.X.Should().Be(5d);
        viewModel.ToolMarker.Y.Should().Be(6d);
        viewModel.ToolMarker.Z.Should().Be(7d);
    }

    [Fact]
    public void UnloadingTheProgram_StopsTheAnimation()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl);

        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600", "G1 X600 F600"]);
        Report(grbl, 100d, 0d, 0d);
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 3);

        WaitFor(() => viewModel.ToolMarker.X > 100d).Should().BeTrue("the animation is running");

        viewModel.ClearCommand.Execute(null);

        viewModel.ToolMarker.X.Should().Be(100d, "a new program starts from what the machine reported");
        viewModel.SegmentCount.Should().Be(0);
    }

    /// <summary>
    /// The view draws the path coarsely while the marker animates (see
    /// <c>ToolpathCanvas.IsPathStrided</c>). A full redraw of a big toolpath costs tens of
    /// milliseconds, and the marker ticks 20 times a second: drawing the whole path on each tick
    /// left the UI thread unable to answer anyone - the app looked frozen and a jog could not be
    /// released.
    /// </summary>
    [Fact]
    public void WhileAMoveIsUnderWay_TheViewIsToldToDrawCoarsely()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl);

        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600", "G1 X600 F600"]);
        Report(grbl, 100d, 0d, 0d);

        viewModel.IsToolMoving.Should().BeFalse("nothing has been sent to the controller yet");

        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 3);

        viewModel.IsToolMoving.Should().BeTrue("the marker is animating, so the path is drawn coarsely");
    }

    [Fact]
    public void WhenTheAnimationEnds_TheViewIsToldToDrawTheCompletePathAgain()
    {
        GCodeViewerViewModel viewModel = CreateViewModel(out IJobRunner jobs, out IGrblProtocol grbl);

        // The second move is 10 mm at 6000 mm/min - a tenth of a second, so it ends on its own.
        viewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F600", "G1 X110 F6000"]);
        Report(grbl, 100d, 0d, 0d);
        jobs.LineCompleted += Raise.Event<EventHandler<int>>(jobs, 3);

        viewModel.IsToolMoving.Should().BeTrue("the second move is being animated");

        WaitFor(() => !viewModel.IsToolMoving).Should().BeTrue(
            "the complete path comes back once the move is over");
    }
}
