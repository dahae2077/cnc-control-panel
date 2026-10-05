/*
 * ToolpathRendererTests.cs - part of GrblPilot UI tests
 *
 * The renderer has to stay usable on programs that are far too big for a full repaint per frame: while
 * the camera moves it draws a coarse copy of the path, then the complete one when the camera comes to
 * rest. Rendered for real (WPF's renderer), so the check is about pixels, not about the intent in the
 * code — carried over from the Avalonia head's E2E suite before that head was deleted.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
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

/// <summary>The toolpath renderer's stride rule, measured in pixels.</summary>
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

        geometry.SegmentCount.Should().BeGreaterThan(ToolpathRenderer.MovingSegmentBudget);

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
            () => new GCodeParser(new NGCExpr(new MachineStateView(new MachineState(), new WorkOffsetSource()))),
            new GCodeGeometryBuilder(() => new GCodeEmulator(), new WorkOffsetSource(), new MachineState()));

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
