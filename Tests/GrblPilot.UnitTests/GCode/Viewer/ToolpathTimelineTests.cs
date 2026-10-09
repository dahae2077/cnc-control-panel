using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins the simulation clock: the path weighted by how long each of its moves takes, and where the tool
/// stands at a given moment — the arithmetic the viewer's playback is built on.
/// </summary>
public class ToolpathTimelineTests
{
    /// <summary>Cutting moves along X, each taking the given time, each on its own line (3, 4, …).</summary>
    private static ToolpathGeometry Path(double[] x, double[] seconds)
    {
        int moves = x.Length - 1;

        var segments = new float[moves * ToolpathGeometry.FloatsPerSegment];
        var kinds = new byte[moves];
        var lines = new uint[moves];
        var times = new float[moves];
        var bounds = new GcodeBoundingBox();

        for (int i = 0; i < moves; i++)
        {
            int offset = i * ToolpathGeometry.FloatsPerSegment;

            segments[offset] = (float)x[i];
            segments[offset + 3] = (float)x[i + 1];

            kinds[i] = (byte)ToolpathMoveType.Cut;
            lines[i] = (uint)(3 + i);
            times[i] = (float)seconds[i];

            bounds.AddPoint(new Point3D(x[i], 0d, 0d));
            bounds.AddPoint(new Point3D(x[i + 1], 0d, 0d));
        }

        bounds.Conclude();

        return new ToolpathGeometry(segments, kinds, lines, bounds, GrblPilot.Core.GCode.Enums.LatheMode.Disabled, times);
    }

    [Fact]
    public void TheTotal_IsTheSumOfTheSegmentTimes()
    {
        var timeline = new ToolpathTimeline(Path([0d, 10d, 20d, 30d], [2d, 3d, 5d]));

        timeline.SegmentCount.Should().Be(3);
        timeline.TotalSeconds.Should().BeApproximately(10d, 1e-6);
        timeline.IsEmpty.Should().BeFalse();
    }

    [Fact]
    public void AtTheStart_NoSegmentIsBehindTheTool()
    {
        ToolpathCursor cursor = new ToolpathTimeline(Path([0d, 10d, 20d], [2d, 3d])).At(0d);

        cursor.ExecutedSegments.Should().Be(0);
        cursor.Position.Should().Be(new Point3D(0d, 0d, 0d));
        cursor.AtEnd.Should().BeFalse();
    }

    [Fact]
    public void PartWayAlongAMove_TheToolIsInterpolatedAndTheMoveIsNotBehindIt()
    {
        // One 20 mm move over four seconds: at one second the tool is a quarter of the way along, and the
        // move it is on is not counted as executed — the same rule the machine's progress uses.
        ToolpathCursor cursor = new ToolpathTimeline(Path([0d, 20d], [4d])).At(1d);

        cursor.Position.X.Should().BeApproximately(5d, 1e-6);
        cursor.ExecutedSegments.Should().Be(0);
        cursor.Seconds.Should().BeApproximately(1d, 1e-6);
    }

    [Fact]
    public void AFinishedMove_IsBehindTheTool()
    {
        // Two 10 mm moves of two seconds each: at three seconds the first is done and the tool is half way
        // along the second.
        ToolpathCursor cursor = new ToolpathTimeline(Path([0d, 10d, 20d], [2d, 2d])).At(3d);

        cursor.ExecutedSegments.Should().Be(1);
        cursor.Position.X.Should().BeApproximately(15d, 1e-6);
    }

    [Fact]
    public void AtTheEnd_EverySegmentIsBehindTheTool()
    {
        ToolpathCursor cursor = new ToolpathTimeline(Path([0d, 10d, 20d], [2d, 3d])).At(5d);

        cursor.ExecutedSegments.Should().Be(2);
        cursor.Position.Should().Be(new Point3D(20d, 0d, 0d));
        cursor.AtEnd.Should().BeTrue();
    }

    [Fact]
    public void ATimeOutsideTheRun_IsClampedToIt()
    {
        var timeline = new ToolpathTimeline(Path([0d, 10d, 20d], [2d, 3d]));

        ToolpathCursor before = timeline.At(-9d);
        before.Seconds.Should().Be(0d);
        before.ExecutedSegments.Should().Be(0);

        ToolpathCursor after = timeline.At(1_000d);
        after.Seconds.Should().BeApproximately(5d, 1e-6);
        after.AtEnd.Should().BeTrue();
    }

    [Fact]
    public void AMoveThatTakesNoTime_IsSkipped()
    {
        // The middle segment is instantaneous, so two seconds in the tool is on the third move, past the
        // first two — a zero-length-in-time move must not stall the clock on itself.
        ToolpathCursor cursor = new ToolpathTimeline(Path([0d, 10d, 20d, 30d], [2d, 0d, 2d])).At(2d);

        cursor.ExecutedSegments.Should().Be(2);
        cursor.Position.X.Should().BeApproximately(20d, 1e-6);
    }

    [Fact]
    public void TheLineFollowsWhereTheToolIs()
    {
        var timeline = new ToolpathTimeline(Path([0d, 10d, 20d], [2d, 3d]));

        timeline.LineAt(0).Should().Be(3, "the first move is on line 3");
        timeline.LineAt(1).Should().Be(4);
        timeline.LineAt(2).Should().Be(5, "past the last move: the whole program reads as run");
    }

    [Fact]
    public void AnEmptyPath_RunsNowhere()
    {
        ToolpathTimeline timeline = ToolpathTimeline.Empty;

        timeline.IsEmpty.Should().BeTrue();
        timeline.TotalSeconds.Should().Be(0d);
        timeline.LineAt(0).Should().Be(0);

        ToolpathCursor cursor = timeline.At(5d);
        cursor.ExecutedSegments.Should().Be(0);
        cursor.AtEnd.Should().BeFalse();
    }

    [Fact]
    public void APathWithNoTimes_IsOverAsSoonAsItBegins()
    {
        // A geometry built without times (hand-made, no rate to charge against) still resolves: the tool is
        // at the start until time has passed, and at the end afterwards.
        ToolpathGeometry geometry = Path([0d, 10d, 20d], [0d, 0d]);
        var timeline = new ToolpathTimeline(geometry);

        timeline.TotalSeconds.Should().Be(0d);
        timeline.At(0d).ExecutedSegments.Should().Be(0);
        timeline.At(0d).Position.Should().Be(new Point3D(0d, 0d, 0d));
        timeline.At(0.1d).ExecutedSegments.Should().Be(2);
        timeline.At(0.1d).Position.Should().Be(new Point3D(20d, 0d, 0d));
    }

    /// <summary>
    /// The timeline plays what the estimate promises: for a program with no move the display filter folds
    /// away, the two come to the same total. That is what lets the viewer's clock be trusted as a preview
    /// of the run's expected time.
    /// </summary>
    [Fact]
    public void TheTimeline_AndTheEstimate_AgreeOnTheSameProgram()
    {
        string[] lines = ["G21", "G0 X0 Y0 Z5", "G1 Z-1 F200", "G1 X60 F60", "G1 Y40 F120", "G0 Z5"];

        double estimate = new ProgramTimeEstimator(
            ViewerTestSupport.CreateCompiler(), () => new GCodeEmulator())
            .Estimate(lines).TotalSeconds;

        double played = new ToolpathTimeline(
            ViewerTestSupport.Build(new GCodeViewerConfig(), lines)).TotalSeconds;

        played.Should().BeApproximately(estimate, 1e-6);
    }
}
