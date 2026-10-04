using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GrblPilot.Avalonia.App.Rendering;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// The tool marker is drawn where the view model says the tool is, which is what makes the
/// animation visible: the view model walks it along the move that has been sent, and this pins
/// that the drawing follows (rendered for real, with Skia).
/// </summary>
public class ViewportDecorRendererTests
{
    private static readonly ViewportSize Viewport = new(400d, 300d);

    [AvaloniaFact]
    public void ToolMarker_IsDrawnAtThePositionItIsGiven()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig();

        // Two positions 40 mm apart, in a view that covers about 100 mm of travel.
        byte[] first = RenderAt(renderer, camera, config, new Point3D(10d, 0d, 0d));
        byte[] second = RenderAt(renderer, camera, config, new Point3D(50d, 0d, 0d));

        CountDrawn(first).Should().BeGreaterThan(0, "the marker must be part of the picture");
        CountDifferences(first, second).Should().BeGreaterThan(0,
            "moving the tool must move what is drawn");
    }

    [AvaloniaFact]
    public void ToolMarker_OfTheSamePosition_IsTheSamePicture()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig();
        var position = new Point3D(25d, 10d, -2d);

        CountDifferences(
            RenderAt(renderer, camera, config, position),
            RenderAt(renderer, camera, config, position)).Should().Be(0,
            "the same state has to render the same way");
    }

    [AvaloniaFact]
    public void CoordinateSystem_IsDrawnOnlyWhenItIsAskedFor()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { ShowGrid = false, ShowAxes = false };
        var tool = new Point3D(0d, 0d, 0d);

        byte[] without = RenderAt(renderer, camera, config, tool);

        config.ShowCoordinateSystem = true;
        byte[] with = RenderAt(renderer, camera, config, tool);

        CountDifferences(without, with).Should().BeGreaterThan(0,
            "the axis triad is what the option turns on");
    }

    [AvaloniaFact]
    public void ViewCube_IsDrawnOnlyWhenItIsAskedFor()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { ShowGrid = false, ShowAxes = false, ShowViewCube = false };
        var tool = new Point3D(0d, 0d, 0d);

        byte[] without = RenderAt(renderer, camera, config, tool);

        config.ShowViewCube = true;
        byte[] with = RenderAt(renderer, camera, config, tool);

        CountDifferences(without, with).Should().BeGreaterThan(0,
            "the view cube is what the option turns on");
    }

    [AvaloniaFact]
    public void ViewCube_FollowsTheCameraOrientation()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { ShowGrid = false, ShowAxes = false, ShowViewCube = true };
        var tool = new Point3D(0d, 0d, 0d);

        byte[] fromAbove = RenderAt(renderer, camera, config, tool);

        camera.Orbit(40d, -20d);
        byte[] orbited = RenderAt(renderer, camera, config, tool);

        CountDifferences(fromAbove, orbited).Should().BeGreaterThan(0,
            "a widget that did not turn with the camera would be no use as a reference");
    }

    private static byte[] RenderAt(ViewportDecorRenderer renderer, ViewerCamera camera,
                                   IGCodeViewerConfig config, Point3D tool)
    {
        var size = new PixelSize((int)Viewport.Width, (int)Viewport.Height);

        using var target = new RenderTargetBitmap(size);
        using (DrawingContext context = target.CreateDrawingContext())
        {
            context.FillRectangle(Brushes.White, new Rect(0, 0, size.Width, size.Height));
            renderer.Render(context, new GcodeBoundingBox(), camera, Viewport, config, tool,
                string.Empty);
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

        return pixels;
    }

    /// <summary>Pixels that are not the white background.</summary>
    private static int CountDrawn(byte[] pixels)
    {
        int drawn = 0;

        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            if (pixels[i] < 200 || pixels[i + 1] < 200 || pixels[i + 2] < 200)
                drawn++;
        }

        return drawn;
    }

    private static int CountDifferences(byte[] before, byte[] after)
    {
        before.Length.Should().Be(after.Length);

        int changed = 0;

        for (int i = 0; i + 3 < before.Length; i += 4)
        {
            if (before[i] != after[i] || before[i + 1] != after[i + 1] || before[i + 2] != after[i + 2])
                changed++;
        }

        return changed;
    }
}
