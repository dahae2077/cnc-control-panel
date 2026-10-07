using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// The viewer's progress highlight follows the coordinates the controller reports, so it can never
/// run ahead of the axes the way an acknowledged-line count does. These pin what "the machine has
/// got this far" means: the segment under the tool is not counted yet, reports that skip moves are
/// caught up with, and progress never goes backwards.
/// </summary>
public class ToolpathProgressTests
{
    /// <summary>Three collinear 10 mm moves: 0→10, 10→20, 20→30.</summary>
    private static ToolpathProgress CollinearPath() =>
        new(ViewerTestSupport.Build("G1 X10 F600", "G1 X20", "G1 X30"));

    [Fact]
    public void Progress_StartsAtTheBeginningOfThePath()
    {
        CollinearPath().ExecutedSegmentCount.Should().Be(0);
    }

    [Fact]
    public void Advance_AtTheStartOfAMove_DoesNotCountThatMove()
    {
        ToolpathProgress progress = CollinearPath();

        progress.Advance(new Point3D(0d, 0d, 0d)).Should().Be(0, "the tool is at the start of the first move");
        progress.Advance(new Point3D(5d, 0d, 0d)).Should().Be(0, "the first move is under way, not done");
    }

    [Fact]
    public void Advance_AtACorner_CountsTheMoveThatEndedThere()
    {
        ToolpathProgress progress = CollinearPath();

        // The corner is shared by the move that ends there and the one that starts there: the tool
        // is running the second, so the first is behind it.
        progress.Advance(new Point3D(10d, 0d, 0d)).Should().Be(1);
        progress.Advance(new Point3D(20d, 0d, 0d)).Should().Be(2);
        progress.Advance(new Point3D(30d, 0d, 0d)).Should().Be(3);
    }

    [Fact]
    public void Advance_WhenReportsSkipMoves_CatchesUp()
    {
        ToolpathProgress progress = CollinearPath();

        // Reports arrive four times a second: on a fast move the machine is several moves further on.
        progress.Advance(new Point3D(25d, 0d, 0d)).Should().Be(2);
    }

    [Fact]
    public void Advance_IgnoresAPositionThatIsNotOnThePath()
    {
        ToolpathProgress progress = CollinearPath();
        progress.Advance(new Point3D(10d, 0d, 0d));

        // The operator jogged away: the tool is not on the program's path, so nothing was executed.
        progress.Advance(new Point3D(15d, 40d, 0d)).Should().Be(1);
    }

    [Fact]
    public void Advance_NeverGoesBackwards()
    {
        ToolpathProgress progress = CollinearPath();
        progress.Advance(new Point3D(20d, 0d, 0d)).Should().Be(2);

        // A second pass over an earlier part of the path must not pull the highlight back.
        progress.Advance(new Point3D(5d, 0d, 0d)).Should().Be(2);
    }

    [Fact]
    public void Advance_PastAMoveShorterThanTheTolerance_IsNotStuckOnIt()
    {
        // 0.02 mm is inside the tolerance window, so its corner cannot be told apart from the start
        // of the next move: the highlight must move on instead of stalling on it, and the move the
        // tool has reached the end of counts as executed.
        ToolpathProgress progress = new(ViewerTestSupport.Build("G1 X0.02 F600", "G1 X10"), 0.05d);

        progress.Advance(new Point3D(10d, 0d, 0d)).Should().Be(2);
    }

    [Fact]
    public void Reset_GoesBackToTheBeginning()
    {
        ToolpathProgress progress = CollinearPath();
        progress.Advance(new Point3D(30d, 0d, 0d)).Should().Be(3);

        progress.Reset();

        progress.ExecutedSegmentCount.Should().Be(0);
        progress.Advance(new Point3D(5d, 0d, 0d)).Should().Be(0);
    }

    [Fact]
    public void Advance_OfAnEmptyToolpath_ChangesNothing()
    {
        var progress = new ToolpathProgress(ToolpathGeometry.Empty);

        progress.Advance(new Point3D(10d, 0d, 0d)).Should().Be(0);
    }

    [Fact]
    public void AWindowOfOneSegment_OnlyReachesTheNextMove()
    {
        // 창은 "보고 하나가 따라잡을 수 있는 세그먼트 수"다: 1로 좁히면 두 이동 뒤는 찾지 못한다.
        ToolpathProgress progress = new(ViewerTestSupport.Build("G1 X10 F600", "G1 X20", "G1 X30"),
            tolerance: ToolpathProgress.DefaultTolerance, window: 1);

        progress.Advance(new Point3D(10d, 0d, 0d)).Should().Be(1, "한 이동 앞은 찾는다");
        progress.Advance(new Point3D(30d, 0d, 0d)).Should().Be(1, "창(1)보다 멀리는 찾지 못한다");

        progress.Advance(new Point3D(20d, 0d, 0d)).Should().Be(2);
        progress.Advance(new Point3D(30d, 0d, 0d)).Should().Be(3);
    }

    [Fact]
    public void IsOnPath_SaysWhetherTheMachineIsOnTheProgramPath()
    {
        ToolpathProgress progress = CollinearPath();

        progress.IsOnPath.Should().BeFalse("nothing has been reported yet");

        progress.Advance(new Point3D(5d, 0d, 0d));
        progress.IsOnPath.Should().BeTrue();

        progress.Advance(new Point3D(15d, 40d, 0d));
        progress.IsOnPath.Should().BeFalse("the operator jogged away from the path");

        progress.Reset();
        progress.IsOnPath.Should().BeFalse("a new program starts from the beginning");
    }

    [Fact]
    public void AToleranceThatMakesNoSense_FallsBackToTheDefault()
    {
        var progress = new ToolpathProgress(ViewerTestSupport.Build("G1 X10 F600"), tolerance: 0d);

        progress.Tolerance.Should().Be(ToolpathProgress.DefaultTolerance);
    }
}
