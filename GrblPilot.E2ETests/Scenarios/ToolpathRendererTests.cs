using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GrblPilot.Avalonia.App.Rendering;
using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using System.Runtime.InteropServices;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// The renderer has to stay usable on programs that are far too big for a full repaint per frame:
/// while the camera moves it draws a coarse copy of the path, then the complete one when the
/// camera comes to rest.
/// <para>
/// Rendered for real (Skia) so the check is about pixels, not about the intent in the code.
/// </para>
/// </summary>
public class ToolpathRendererTests
{
    private static readonly ViewportSize Viewport = new(400d, 300d);

    [AvaloniaFact]
    public void MovingFrame_DrawsFewerPixelsThanTheCompletePath()
    {
        // Well past the moving-frame budget, so the coarse frame really is a stride of the path.
        ToolpathGeometry geometry = BuildLargeToolpath(12000);
        var renderer = new ToolpathRenderer();
        var camera = new ViewerCamera();

        camera.FitToBox(geometry.Bounds, Viewport);

        geometry.SegmentCount.Should().BeGreaterThan(ToolpathRenderer.MovingSegmentBudget);

        int complete = CountDrawnPixels(renderer, geometry, camera, moving: false);
        int moving = CountDrawnPixels(renderer, geometry, camera, moving: true);

        complete.Should().BeGreaterThan(1000, "the complete path is drawn");
        moving.Should().BeGreaterThan(100, "the coarse frame still shows the path");
        moving.Should().BeLessThan(complete,
            "a moving frame draws a stride of the program, not all of it");
    }

    [AvaloniaFact]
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
    /// Every block changes X, Y and Z, so each one becomes exactly one segment: the count of
    /// segments is what decides whether the moving frame is drawn coarsely.
    /// </remarks>
    private static ToolpathGeometry BuildLargeToolpath(int moves)
    {
        var lines = new List<string> { "G21", "G90", "G0 X0 Y0 Z5" };

        for (int i = 0; i < moves; i++)
        {
            // Dense enough that a stride of the path visibly draws fewer pixels.
            lines.Add($"G1 X{i % 400 * 0.25} Y{i / 400 * 0.25} Z{(i % 2 == 0 ? -1d : -0.5d)} F400");
        }

        IViewerProgramLoader loader = new ViewerProgramLoader(
            () => new GCodeParser(new NGCExpr(new MachineStateView(new MachineState(), new WorkOffsetSource()))),
            new GCodeGeometryBuilder(() => new GCodeEmulator(), new WorkOffsetSource(),
                new MachineState()));

        return loader.Load(lines, new GCodeViewerConfig());
    }

    /// <summary>Count the pixels the renderer actually wrote.</summary>
    private static int CountDrawnPixels(ToolpathRenderer renderer, ToolpathGeometry geometry,
                                        ViewerCamera camera, bool moving)
    {
        var size = new PixelSize((int)Viewport.Width, (int)Viewport.Height);

        using var target = new RenderTargetBitmap(size);
        using (DrawingContext context = target.CreateDrawingContext())
        {
            context.FillRectangle(Brushes.White, new Rect(0, 0, size.Width, size.Height));
            renderer.Render(context, geometry, camera, Viewport, new GCodeViewerConfig(), 0, moving);
        }

        int length = size.Width * size.Height * 4;
        var pixels = new byte[length];
        IntPtr buffer = Marshal.AllocHGlobal(length);

        try
        {
            target.CopyPixels(new PixelRect(0, 0, size.Width, size.Height), buffer, length,
                size.Width * 4);
            Marshal.Copy(buffer, pixels, 0, length);
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        int drawn = 0;

        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            // The canvas starts white and the path is stroked in strong colours.
            if (pixels[i] < 200 || pixels[i + 1] < 200 || pixels[i + 2] < 200)
                drawn++;
        }

        return drawn;
    }
}
