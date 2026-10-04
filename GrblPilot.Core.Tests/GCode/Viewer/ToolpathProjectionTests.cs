using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins what the renderer receives each frame: segments grouped by move type, the executed
/// overlay, culling of what the view cannot show, and buffer reuse across frames.
/// </summary>
public class ToolpathProjectionTests
{
    private static readonly ViewportSize Viewport = new(800d, 600d);

    [Fact]
    public void Project_GroupsSegmentsByMoveType()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5", "G1 X20 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection);

        projection.RapidLength.Should().Be(4, "one rapid segment is four floats");
        projection.CutLength.Should().Be(4);
        projection.RetractLength.Should().Be(0);
        projection.ExecutedLength.Should().Be(0);
        projection.HasContent.Should().BeTrue();
    }

    [Fact]
    public void Project_FillsTheHighlightBufferWithTheExecutedPrefix()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5", "G1 X20 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 1, projection);

        projection.ExecutedLength.Should().Be(4);
        projection.Executed.Take(4).Should().Equal(projection.Rapid.Take(4),
            "the executed overlay repeats the first segment's pixel pair");
    }

    [Fact]
    public void Project_ClampsAnOutOfRangeExecutedCount()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5", "G1 X20 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 99, projection);

        projection.ExecutedLength.Should().Be(8);
    }

    [Fact]
    public void Project_DropsSegmentsThatReachBehindTheCamera()
    {
        // The default camera sits 100 units above the origin, so the move to Z=200 ends behind it.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z50", "G0 X20 Z200");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection);

        projection.RapidLength.Should().Be(4, "only the fully visible move survives");
    }

    [Fact]
    public void Project_KeepsSegmentsThatCrossTheViewportAndDropsThoseFullyOutside()
    {
        // The default view spans about ±55 units of X. The first move crosses the visible area
        // (it starts at the origin); the second one lies entirely beyond it.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X500", "G0 X600");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection);

        projection.RapidLength.Should().Be(4, "only the segment with both endpoints outside is dropped");
        projection.HasContent.Should().BeTrue();
    }

    [Fact]
    public void Project_ReusesItsBuffersBetweenFrames()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5", "G1 X20 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection);
        int rapidLength = projection.RapidLength;
        float[] rapidBuffer = projection.Rapid;

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection);

        projection.RapidLength.Should().Be(rapidLength, "each frame starts from an empty buffer");
        projection.Rapid.Should().BeSameAs(rapidBuffer, "the buffer is grown once and reused");
    }

    [Fact]
    public void Project_DoesNothingForAnEmptyViewport()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), new ViewportSize(0d, 0d), 0, projection);

        projection.HasContent.Should().BeFalse();
    }

    [Fact]
    public void Project_DoesNothingForEmptyGeometry()
    {
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(ToolpathGeometry.Empty, new ViewerCamera(), Viewport, 0, projection);

        projection.HasContent.Should().BeFalse();
    }

    [Fact]
    public void Project_CentresAFittedToolpathInTheViewport()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X-25 Y-25 Z0", "G1 X25 Y25 Z0");
        var camera = new ViewerCamera();
        camera.FitToBox(geometry.Bounds, Viewport);
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, camera, Viewport, 0, projection);

        projection.RapidLength.Should().Be(4, "the rapid stays inside the fitted view");
        projection.CutLength.Should().Be(4, "the cut stays inside the fitted view");
        projection.Cut[0].Should().BeInRange(0f, (float)Viewport.Width);
        projection.Cut[1].Should().BeInRange(0f, (float)Viewport.Height);
    }

    [Fact]
    public void Project_WithAStride_DrawsEveryNthSegment()
    {
        // A large program is drawn coarsely while the camera moves. Stride 2 of these four moves
        // draws the first and the third, both rapids, so the coarse frame still shows the path.
        ToolpathGeometry geometry = ViewerTestSupport.Build(
            "G0 X10 Z5", "G1 X20 Z-2", "G0 X30 Z5", "G1 X40 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection, stride: 2);

        geometry.SegmentCount.Should().Be(4);
        projection.RapidLength.Should().Be(8, "the 1st and 3rd segments are the two rapids");
        projection.CutLength.Should().Be(0, "the 2nd and 4th segments are skipped");
    }

    [Fact]
    public void Project_WithAStrideBelowOne_DrawsEverything()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5", "G1 X20 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection, stride: 0);

        projection.RapidLength.Should().Be(4);
        projection.CutLength.Should().Be(4);
    }

    [Theory]
    [InlineData(100, 8000, 1)]        // inside the budget: draw everything
    [InlineData(8000, 8000, 1)]
    [InlineData(16000, 8000, 2)]
    [InlineData(50001, 8000, 7)]      // rounded up, so at most the budget is drawn
    public void StrideFor_KeepsAMovingFrameWithinTheBudget(int segmentCount, int budget, int expected)
    {
        int stride = ToolpathProjector.StrideFor(segmentCount, budget);

        stride.Should().Be(expected);

        int drawn = (segmentCount + stride - 1) / stride;

        drawn.Should().BeLessThanOrEqualTo(budget);
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(100, -5)]
    public void StrideFor_WithABudgetThatMakesNoSense_DrawsEverything(int segmentCount, int budget)
    {
        ToolpathProjector.StrideFor(segmentCount, budget).Should().Be(1);
    }
}
