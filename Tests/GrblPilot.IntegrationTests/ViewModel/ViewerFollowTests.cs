using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Services;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.UI.Features.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins what the viewer's machine tracking does on its own: the path it is given, the progress the
/// reported coordinates put the machine at, the line reached, and the marker that is animated to each
/// report.
/// </summary>
/// <remarks>
/// The same contract the view model is held to (<c>GCodeViewerToolMotionTests</c>), stated at the
/// collaborator: the view model only re-publishes it, so this is where the behaviour is pinned.
/// </remarks>
public class ViewerFollowTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    /// <summary>A follow over a scripted controller, with the runner standing still unless told otherwise.</summary>
    private static ViewerFollow Create(out IJobRunner jobs, out IControllerProtocol controller,
                                       JobState state = JobState.Idle)
    {
        jobs = Substitute.For<IJobRunner>();
        jobs.State.Returns(state);
        controller = Substitute.For<IControllerProtocol>();

        return new ViewerFollow(jobs, controller, new ImmediateUiDispatcher());
    }

    private static void Report(IControllerProtocol controller, double x, double y = 0d, double z = 0d)
    {
        var report = new ControllerState { MachinePosition = new Point6D { X = x, Y = y, Z = z } };
        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(controller, report);
    }

    private static void ReportState(IJobRunner jobs, JobState state) =>
        jobs.StateChanged += Raise.Event<EventHandler<JobState>>(jobs, state);

    private static bool WaitFor(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && watch.Elapsed < Timeout)
            Thread.Sleep(20);

        return condition();
    }

    [Fact]
    public void TrackingAPath_StartsItsProgressOver()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);

        // Three 10 mm moves: -5→5, 5→15, 15→25.
        follow.Track(ViewerGeometryFixture.AlongX(-5d, 5d, 15d, 25d));
        Report(controller, 15d);

        follow.ExecutedSegmentCount.Should().Be(2, "the machine is at the end of the second move");

        follow.Track(ViewerGeometryFixture.AlongX(-5d, 5d));

        follow.ExecutedSegmentCount.Should().Be(0, "a new path has not been run yet");
        follow.MachineLine.Should().Be(0, "and no line of it has been reached");
    }

    [Fact]
    public void TheProgressFollowsTheReportedCoordinates()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);
        follow.Track(ViewerGeometryFixture.AlongX(0d, 10d, 20d, 30d));

        Report(controller, 5d);
        follow.ExecutedSegmentCount.Should().Be(0, "the first move is under way, not done");

        Report(controller, 10d);
        follow.ExecutedSegmentCount.Should().Be(1);

        Report(controller, 30d);
        follow.ExecutedSegmentCount.Should().Be(3, "the machine has reached the end of the path");
    }

    [Fact]
    public void TheMachineLine_FollowsTheMachine()
    {
        ViewerFollow follow = Create(out IJobRunner jobs, out IControllerProtocol controller);
        follow.Track(ViewerGeometryFixture.AlongX(0d, 10d, 20d));

        follow.MachineLine.Should().Be(0, "nothing has been sent yet");

        ReportState(jobs, JobState.Running);
        Report(controller, 5d);

        follow.MachineLine.Should().Be(3, "the first move is line 3 and is the one being cut");

        Report(controller, 20d);
        follow.MachineLine.Should().Be(5, "past the last move: the whole program reads as executed");
    }

    [Fact]
    public void TheMachineLine_StaysAtZeroUntilARunIsUnderWay()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);
        follow.Track(ViewerGeometryFixture.AlongX(0d, 10d, 20d));

        // The tool is parked at the start of the first move and nothing is running: no line has been
        // reached, so the listing must not claim the first move is being cut.
        Report(controller, 0d);

        follow.MachineLine.Should().Be(0);
    }

    [Fact]
    public void TheMachineLine_KeepsTheLastLineWhenTheMachineLeavesThePath()
    {
        ViewerFollow follow = Create(out IJobRunner jobs, out IControllerProtocol controller);
        follow.Track(ViewerGeometryFixture.AlongX(0d, 10d, 20d));

        ReportState(jobs, JobState.Running);
        Report(controller, 15d);

        follow.MachineLine.Should().Be(4, "the second move (line 4) is under the tool");

        // The operator jogged away: the listing must not jump back to "nothing has run".
        Report(controller, 15d, 50d);

        follow.MachineLine.Should().Be(4);
    }

    [Fact]
    public void IsJobRunning_FollowsTheRunner()
    {
        ViewerFollow idle = Create(out IJobRunner stopped, out _);
        idle.IsJobRunning.Should().BeFalse("a runner that is standing still is not running the program");

        ViewerFollow running = Create(out _, out _, JobState.Running);
        running.IsJobRunning.Should().BeTrue(
            "a viewer built while the program runs has to know it from the start");

        ReportState(stopped, JobState.Running);
        idle.IsJobRunning.Should().BeTrue();

        ReportState(stopped, JobState.Completed);
        idle.IsJobRunning.Should().BeFalse();
    }

    [Fact]
    public void TheMarkerTravelsToTheReportedPosition_AndNeverPastIt()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);
        follow.Track(ViewerGeometryFixture.AlongX(0d, 100d));

        Report(controller, 100d);

        WaitFor(() => follow.ToolMarker.X > 0d).Should().BeTrue("the marker is moving towards the report");

        follow.ToolMarker.X.Should().BeLessThanOrEqualTo(100d, "it cannot run ahead of the machine");

        WaitFor(() => follow.ToolMarker.X == 100d).Should().BeTrue(
            "the marker arrives at the position the controller reported");
    }

    /// <summary>
    /// The last report of a move can arrive before the marker has finished travelling to the one before
    /// it. Nothing newer follows — a standing machine repeats itself — so that report must not be lost.
    /// </summary>
    [Fact]
    public void AReportThatArrivesMidTravel_IsWhereTheMarkerEndsUp()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);

        Report(controller, 29d);
        follow.IsToolMoving.Should().BeTrue("the second report has to land while the marker is travelling");
        Report(controller, 30d);
        Report(controller, 30d);

        WaitFor(() => !follow.IsToolMoving).Should().BeTrue("the marker comes to rest");
        follow.ToolMarker.X.Should().Be(30d, "the machine stopped at the last position it reported");
    }

    [Fact]
    public void WithoutAPath_TheMarkerStillFollowsTheMachine()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);

        Report(controller, 5d, 6d, 7d);

        WaitFor(() => follow.ToolMarker.X == 5d).Should().BeTrue("a jog moves the tool as well");
        follow.ToolMarker.Y.Should().Be(6d);
        follow.ToolMarker.Z.Should().Be(7d);
    }

    [Fact]
    public void TrackingAPath_StopsAFollowStillInFlight()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);
        follow.Track(ViewerGeometryFixture.AlongX(0d, 100d));

        Report(controller, 100d);
        WaitFor(() => follow.IsToolMoving).Should().BeTrue("the marker is on its way");

        follow.Track(ViewerGeometryFixture.AlongX(0d, 10d));

        follow.IsToolMoving.Should().BeFalse();
        follow.ToolMarker.X.Should().Be(100d,
            "the marker keeps the position the machine reported; only its estimate starts over");
    }

    [Fact]
    public void ALatheProgramInDiameterMode_IsFollowedInTheSameFrameAsThePath()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);

        ToolpathGeometry along = ViewerGeometryFixture.AlongX(0d, 10d, 20d);
        var diameter = new ToolpathGeometry(along.Segments, along.Kinds, along.LineNumbers,
            along.Bounds, LatheMode.Diameter);

        follow.Track(diameter);

        // The path was built at the radius while the controller names X as a diameter: the report is
        // halved before it is matched, or the tool draws twice as far out as the part.
        Report(controller, 20d);

        follow.ToolPosition.X.Should().Be(10d);
        follow.ExecutedSegmentCount.Should().Be(1, "at the radius, X10 is the end of the first move");
    }

    [Fact]
    public void AfterDispose_AReportChangesNothing()
    {
        ViewerFollow follow = Create(out _, out IControllerProtocol controller);
        follow.Track(ViewerGeometryFixture.AlongX(0d, 10d, 20d));

        follow.Dispose();
        Report(controller, 20d);

        follow.ToolPosition.X.Should().Be(0d, "the viewer has stopped listening to the controller");
        follow.ExecutedSegmentCount.Should().Be(0);
    }
}
