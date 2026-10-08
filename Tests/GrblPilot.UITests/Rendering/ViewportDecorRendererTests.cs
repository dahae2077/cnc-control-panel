/*
 * ViewportDecorRendererTests.cs - part of GrblPilot UI tests
 *
 * The tool marker is drawn where the view model says the tool is, which is what makes the animation
 * visible: the view model walks it along the move that has been sent, and this pins that the drawing
 * follows — and that the options really turn their decoration on and off. Rendered for real, carried
 * over from the Avalonia head's E2E suite before that head was deleted.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Wpf.App.Rendering;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UITests.Rendering;

/// <summary>The viewport decorations: tool marker, coordinate triad, view cube, work envelope.</summary>
public class ViewportDecorRendererTests
{
    private static readonly ViewportSize Viewport = new(400d, 300d);
    private const double PixelsPerDip = 1.0;

    [Fact]
    public void ToolMarker_IsDrawnAtThePositionItIsGiven()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig();

        // Two positions 40 mm apart, in a view that covers about 100 mm of travel.
        byte[] first = Render(renderer, camera, config, new Point3D(10d, 0d, 0d));
        byte[] second = Render(renderer, camera, config, new Point3D(50d, 0d, 0d));

        CountDrawn(first).Should().BeGreaterThan(0, "the marker must be part of the picture");
        CountDifferences(first, second).Should().BeGreaterThan(0, "moving the tool must move what is drawn");
    }

    [Fact]
    public void ToolMarker_OfTheSamePosition_IsTheSamePicture()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig();
        var position = new Point3D(25d, 10d, -2d);

        CountDifferences(
                Render(renderer, camera, config, position),
                Render(renderer, camera, config, position))
            .Should().Be(0, "the same state has to render the same way");
    }

    [Fact]
    public void CoordinateSystem_IsDrawnOnlyWhenItIsAskedFor()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { ShowGrid = false, ShowAxes = false };
        var tool = new Point3D(0d, 0d, 0d);

        byte[] without = Render(renderer, camera, config, tool);

        config.ShowCoordinateSystem = true;
        byte[] with = Render(renderer, camera, config, tool);

        CountDifferences(without, with).Should().BeGreaterThan(0,
            "the axis triad is what the option turns on");
    }

    [Fact]
    public void ViewCube_IsDrawnOnlyWhenItIsAskedFor()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { ShowGrid = false, ShowAxes = false, ShowViewCube = false };
        var tool = new Point3D(0d, 0d, 0d);

        byte[] without = Render(renderer, camera, config, tool);

        config.ShowViewCube = true;
        byte[] with = Render(renderer, camera, config, tool);

        CountDifferences(without, with).Should().BeGreaterThan(0,
            "the view cube is what the option turns on");
    }

    [Fact]
    public void WorkEnvelope_IsDrawnOnlyWhenTheMachineReportsTravel()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig
        {
            ShowGrid = false,
            ShowAxes = false,
            ShowWorkEnvelope = true,
        };
        var tool = new Point3D(0d, 0d, 0d);
        var travel = new GcodeBoundingBox();

        // Axis indices are X=0, Y=1, Z=2 (the box carries all nine axes).
        travel.AddPoint(new Point3D(0d, 0d, -50d));
        travel.AddPoint(new Point3D(200d, 150d, 0d));
        travel.Conclude();

        byte[] without = Render(renderer, camera, config, tool);
        byte[] with = Render(renderer, camera, config, tool, travel);

        CountDifferences(without, with).Should().BeGreaterThan(0,
            "the dashed travel box must appear once the limits are known");
    }

    [Fact]
    public void ViewCube_FollowsTheCameraOrientation()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { ShowGrid = false, ShowAxes = false, ShowViewCube = true };
        var tool = new Point3D(0d, 0d, 0d);

        byte[] fromAbove = Render(renderer, camera, config, tool);

        camera.Orbit(40d, -20d);
        byte[] orbited = Render(renderer, camera, config, tool);

        CountDifferences(fromAbove, orbited).Should().BeGreaterThan(0,
            "a widget that did not turn with the camera would be no use as a reference");
    }

    private static byte[] Render(ViewportDecorRenderer renderer, ViewerCamera camera,
                                 IGCodeViewerConfig config, Point3D tool, GcodeBoundingBox? envelope = null)
    {
        int width = (int)Viewport.Width;
        int height = (int)Viewport.Height;

        var visual = new DrawingVisual();

        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            renderer.Render(context, new GcodeBoundingBox(), camera, Viewport, config, tool,
                string.Empty, PixelsPerDip, envelope);
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        int stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);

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
