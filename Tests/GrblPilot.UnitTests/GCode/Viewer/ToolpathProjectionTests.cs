using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins what the renderer receives each frame: segments grouped by move type, the executed overlay,
/// culling of what the view cannot show, buffer reuse across frames, and the stride a frame drawn from
/// a program too large for it is limited to.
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

    [Fact]
    public void StrideForLength_LeavesAPathThatFitsTheBudgetAlone()
    {
        ToolpathGeometry geometry = LongPasses(30);
        var camera = Fitted(geometry);

        ToolpathProjector.StrideForLength(geometry, camera, Viewport, pixelBudget: 1_000_000)
            .Should().Be(1);
    }

    [Fact]
    public void StrideForLength_StepsOverAPathThatDoesNotFit()
    {
        // Thirty passes across the pane paint far more than a small budget allows, so a moving frame
        // takes every nth move — and a smaller budget never means fewer of them.
        ToolpathGeometry geometry = LongPasses(30);
        var camera = Fitted(geometry);

        int wide = ToolpathProjector.StrideForLength(geometry, camera, Viewport, pixelBudget: 40_000);
        int narrow = ToolpathProjector.StrideForLength(geometry, camera, Viewport, pixelBudget: 4_000);

        wide.Should().BeGreaterThan(1, "the budget is far below what the path paints");
        narrow.Should().BeGreaterThanOrEqualTo(wide, "a smaller budget can never draw more");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void StrideForLength_WithoutABudget_DrawsEverything(int pixelBudget)
    {
        ToolpathGeometry geometry = LongPasses(30);

        ToolpathProjector.StrideForLength(geometry, Fitted(geometry), Viewport, pixelBudget)
            .Should().Be(1);
    }

    /// <summary>A raster of long passes: few moves, each painting much of the pane.</summary>
    private static ToolpathGeometry LongPasses(int passes)
    {
        var blocks = new List<string> { "G21", "G90", "G0 X0 Y0" };

        for (int pass = 0; pass < passes; pass++)
        {
            double y = pass * 2d;

            blocks.Add($"G0 X{(pass % 2 == 0 ? 0 : 100)} Y{y}");
            blocks.Add($"G1 X{(pass % 2 == 0 ? 100 : 0)} Y{y} F600");
        }

        return ViewerTestSupport.Build(blocks.ToArray());
    }

    private static ViewerCamera Fitted(ToolpathGeometry geometry)
    {
        var camera = new ViewerCamera();
        camera.SetViewMode(ViewerCamera.ModeXY);
        camera.FitToBox(geometry.Bounds, Viewport);

        return camera;
    }

    [Fact]
    public void Project_WithARange_DrawsOnlyThatRange()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build(
            "G0 X10 Z5", "G1 X20 Z-2", "G0 X30 Z5", "G1 X40 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection, stride: 1,
            from: 1, to: 3);

        geometry.SegmentCount.Should().Be(4);
        projection.RapidLength.Should().Be(4, "the 3rd segment is a rapid");
        projection.CutLength.Should().Be(4, "the 2nd segment is a cut");
    }

    [Fact]
    public void Project_InSlices_DrawsWhatTheWholePathDraws()
    {
        // The complete path is painted a slice a frame, so the slices together must be the path — each
        // one cleared, which is why they are added up here rather than compared in place.
        ToolpathGeometry geometry = LongPasses(30);
        var camera = Fitted(geometry);
        var whole = new ToolpathProjection();
        var slice = new ToolpathProjection();

        ToolpathProjector.Project(geometry, camera, Viewport, 0, whole);

        const int Slices = 7;
        int cut = 0;
        int rapid = 0;

        for (int part = 0; part < Slices; part++)
        {
            int count = geometry.SegmentCount;

            ToolpathProjector.Project(geometry, camera, Viewport, 0, slice, stride: 1,
                from: (int)((long)count * part / Slices),
                to: (int)((long)count * (part + 1) / Slices));

            cut += slice.CutLength;
            rapid += slice.RapidLength;
        }

        cut.Should().Be(whole.CutLength, "the slices add up to the path");
        rapid.Should().Be(whole.RapidLength);
    }

    [Fact]
    public void Project_MarksTheMoveOfThePickedLine()
    {
        // The move of the line the listing has picked is what the view draws emphasized over the path.
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5", "G1 X20 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection,
            pickedLine: geometry.LineNumbers[1]);

        projection.PickedLength.Should().Be(4, "the move that came from the picked line is marked");
        projection.Picked.Take(4).Should().Equal(projection.Cut.Take(4),
            "the mark repeats the pixel pair of the move it names");
    }

    [Fact]
    public void Project_WithoutAPickedLine_MarksNothing()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5", "G1 X20 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection);

        projection.PickedLength.Should().Be(0, "nothing is selected in the listing");
    }

    [Fact]
    public void Project_WithAPickedLineTheProgramDoesNotHave_MarksNothing()
    {
        ToolpathGeometry geometry = ViewerTestSupport.Build("G0 X10 Z5", "G1 X20 Z-2");
        var projection = new ToolpathProjection();

        ToolpathProjector.Project(geometry, new ViewerCamera(), Viewport, 0, projection, pickedLine: 9999u);

        projection.PickedLength.Should().Be(0, "a line this program does not have belongs to no move");
    }
}
