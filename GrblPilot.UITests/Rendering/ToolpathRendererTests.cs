/*
 * ToolpathRendererTests.cs - part of GrblPilot UI tests
 *
 * The renderer has to stay usable on programs that are far too big for a full repaint per frame: while
 * the camera moves it draws a coarse copy of the path, then the complete one when the camera comes to
 * rest. It also has to draw those programs in a shape WPF can afford — a figure per run of moves that
 * meet, not a figure per move. Rendered for real (WPF's renderer), so the check is about pixels, not
 * about the intent in the code — carried over from the Avalonia head's E2E suite before that head was
 * deleted.
 *
 * v0.02 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Machine;
using GrblPilot.Wpf.App.Rendering;

namespace GrblPilot.UITests.Rendering;

/// <summary>The toolpath renderer's stride rule and geometry rule, measured in pixels.</summary>
public class ToolpathRendererTests
{
    private static readonly ViewportSize Viewport = new(400d, 300d);

    [Fact]
    public void MovingFrame_DrawsFewerPixelsThanTheCompletePath()
    {
        ToolpathGeometry geometry = BuildLargeToolpath(12_000);
        var renderer = new ToolpathRenderer();
        var camera = new ViewerCamera();

        camera.FitToBox(geometry.Bounds, Viewport);

        geometry.SegmentCount.Should().BeGreaterThan(ToolpathRenderer.MovingPixelBudget,
            "the budget is counted in pixels, so this program only exceeds it by what it paints");

        int complete = CountDrawnPixels(renderer, geometry, camera, moving: false);
        int moving = CountDrawnPixels(renderer, geometry, camera, moving: true);

        complete.Should().BeGreaterThan(1_000, "the complete path is drawn");
        moving.Should().BeGreaterThan(100, "the coarse frame still shows the path");
        moving.Should().BeLessThan(complete, "a moving frame draws a stride of the program, not all of it");
    }

    [Fact]
    public void SmallProgram_IsDrawnTheSameWayWhetherTheCameraMoves()
    {
        ToolpathGeometry geometry = BuildLargeToolpath(10);
        var renderer = new ToolpathRenderer();
        var camera = new ViewerCamera();

        camera.FitToBox(geometry.Bounds, Viewport);

        CountDrawnPixels(renderer, geometry, camera, moving: true)
            .Should().Be(CountDrawnPixels(renderer, geometry, camera, moving: false),
                "a program inside the budget is never drawn coarsely");
    }

    [Fact]
    public void BuildGeometry_JoinsSegmentsThatMeetIntoOneStroke()
    {
        // Five moves that form one continuous path: each one ends where the next begins.
        float[] segments =
        [
            0f, 0f, 10f, 0f,
            10f, 0f, 10f, 10f,
            10f, 10f, 0f, 10f,
            0f, 10f, 0f, 0f,
            0f, 0f, 5f, 5f
        ];

        CountStrokes(ToolpathRenderer.BuildGeometry(segments, segments.Length)).Should().Be(1,
            "a run of moves that meet is one figure, which is what makes a large program affordable");
    }

    [Fact]
    public void BuildGeometry_StartsANewFigureWhereTheToolLifts()
    {
        // A facing raster: one pass, a lift, then two moves of the next pass. The two passes are
        // separate figures — joining them would draw a line across the part that the machine never cut.
        float[] segments =
        [
            0f, 0f, 10f, 0f,
            0f, 5f, 10f, 5f,
            10f, 5f, 20f, 5f
        ];

        CountStrokes(ToolpathRenderer.BuildGeometry(segments, segments.Length)).Should().Be(2);
    }

    [Fact]
    public void BuildGeometry_DrawsWhatAFigurePerSegmentDraws()
    {
        // The same continuous path drawn both ways: joining the runs is a performance rule, not a
        // licence to change the picture.
        float[] segments = ContinuousPath(400);

        int joined = CountPixels(ToolpathRenderer.BuildGeometry(segments, segments.Length));
        int separate = CountPixels(FigurePerSegment(segments, segments.Length));

        joined.Should().BeGreaterThan(1_000, "the path is drawn");
        joined.Should().BeInRange((int)(separate * 0.98), (int)(separate * 1.02),
            "the same moves must put the same ink on the screen");
    }

    [Fact]
    public void BuildGeometry_OfNothingDrawsNothing()
    {
        CountStrokes(ToolpathRenderer.BuildGeometry([], 0)).Should().Be(0);
    }

    /// <summary>
    /// How many separate strokes a geometry draws.
    /// </summary>
    /// <remarks>
    /// A stream geometry keeps its figures to itself, so the count is read back from the stroke it
    /// would leave: widening the path by a pen gives one outline per run of moves that meet. Segments
    /// marked as not stroked are ignored by this, which is why the renderer's figures matter.
    /// </remarks>
    private static int CountStrokes(StreamGeometry geometry) =>
        geometry.GetWidenedPathGeometry(new Pen(Brushes.Black, 1d)).Figures.Count;

    /// <summary>A continuous serpentine in pixels: every segment meets the next.</summary>
    private static float[] ContinuousPath(int segments)
    {
        const float Start = 60f;
        const float Step = 8f;
        const int PerRow = 15;

        var buffer = new float[segments * 4];
        float x = Start;
        float y = Start;

        for (int i = 0; i < segments; i++)
        {
            bool rightwards = i / PerRow % 2 == 0;
            bool endOfRow = i % PerRow == PerRow - 1;

            float nextX = endOfRow ? x : x + (rightwards ? Step : -Step);
            float nextY = endOfRow ? y + Step : y;

            buffer[i * 4] = x;
            buffer[i * 4 + 1] = y;
            buffer[i * 4 + 2] = nextX;
            buffer[i * 4 + 3] = nextY;

            x = nextX;
            y = nextY;
        }

        return buffer;
    }

    /// <summary>The geometry a figure per segment would make, as the reference to compare against.</summary>
    private static StreamGeometry FigurePerSegment(float[] segments, int length)
    {
        var geometry = new StreamGeometry();

        using (StreamGeometryContext stream = geometry.Open())
        {
            for (int i = 0; i + 3 < length; i += 4)
            {
                stream.BeginFigure(new Point(segments[i], segments[i + 1]), false, false);
                stream.LineTo(new Point(segments[i + 2], segments[i + 3]), true, false);
            }
        }

        geometry.Freeze();
        return geometry;
    }

    /// <summary>Counts the pixels a geometry strokes, on a white background.</summary>
    private static int CountPixels(StreamGeometry geometry)
    {
        int width = (int)Viewport.Width;
        int height = (int)Viewport.Height;

        var visual = new DrawingVisual();

        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            context.DrawGeometry(null, new Pen(Brushes.Black, 1d), geometry);
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        int stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);

        int drawn = 0;

        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            if (pixels[i] < 200 || pixels[i + 1] < 200 || pixels[i + 2] < 200)
                drawn++;
        }

        return drawn;
    }

    /// <summary>A zig-zag with <paramref name="moves"/> cutting moves, in millimetres.</summary>
    /// <remarks>
    /// Every block changes X, Y and Z, so each one becomes exactly one segment: the count of segments
    /// is what decides whether the moving frame is drawn coarsely.
    /// </remarks>
    private static ToolpathGeometry BuildLargeToolpath(int moves)
    {
        var lines = new List<string> { "G21", "G90", "G0 X0 Y0 Z5" };

        for (int i = 0; i < moves; i++)
            lines.Add($"G1 X{i % 400 * 0.25} Y{i / 400 * 0.25} Z{(i % 2 == 0 ? -1d : -0.5d)} F400");

        IViewerProgramLoader loader = new ViewerProgramLoader(
            new GCodeProgramCompiler(
                () => new GCodeParser(new NGCExpr(new MachineStateView(new MachineState(), new WorkOffsetSource())))),
            new GCodeGeometryBuilder(() => new GCodeEmulator(), new WorkOffsetSource(), new MachineState(),
                new NullToolLengthSource()));

        return loader.Load(lines, new GCodeViewerConfig());
    }

    /// <summary>Counts the pixels the renderer actually wrote, on a white background.</summary>
    private static int CountDrawnPixels(ToolpathRenderer renderer, ToolpathGeometry geometry,
                                        ViewerCamera camera, bool moving)
    {
        byte[] pixels = Render(renderer, geometry, camera, moving);
        int drawn = 0;

        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            // The canvas starts white and the path is stroked in strong colours.
            if (pixels[i] < 200 || pixels[i + 1] < 200 || pixels[i + 2] < 200)
                drawn++;
        }

        return drawn;
    }

    private static byte[] Render(ToolpathRenderer renderer, ToolpathGeometry geometry,
                                 ViewerCamera camera, bool moving)
    {
        int width = (int)Viewport.Width;
        int height = (int)Viewport.Height;

        var visual = new DrawingVisual();

        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            renderer.Render(context, geometry, camera, Viewport, new GCodeViewerConfig(), 0, moving);
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        int stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);

        return pixels;
    }
}
