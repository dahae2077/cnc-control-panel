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

using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.App.Rendering;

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

    /// <summary>
    /// The measurements are drawn over the path, which is the whole point of them: the readout is only
    /// ever wanted where the path is, so it cannot be the path's underlay.
    /// </summary>
    [Fact]
    public void Measurement_IsDrawnOnlyWhenThereIsOne()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { BlackBackground = true };

        byte[] without = RenderOverlay(renderer, camera, config, []);
        byte[] with = RenderOverlay(renderer, camera, config,
            [Distance(new Point3D(-20d, 0d, 0d), new Point3D(20d, 0d, 0d))]);

        CountDifferences(without, with).Should().BeGreaterThan(0,
            "a taken measurement must be drawn");
    }

    [Fact]
    public void EveryMeasurementTaken_IsDrawn()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { BlackBackground = true };

        byte[] one = RenderOverlay(renderer, camera, config,
            [Distance(new Point3D(-20d, 0d, 0d), new Point3D(-10d, 0d, 0d))]);

        byte[] two = RenderOverlay(renderer, camera, config,
            [Distance(new Point3D(-20d, 0d, 0d), new Point3D(-10d, 0d, 0d)),
             Distance(new Point3D(10d, 0d, 0d), new Point3D(20d, 0d, 0d))]);

        CountDifferences(one, two).Should().BeGreaterThan(0,
            "the measurements taken stay drawn beside each other");
    }

    [Fact]
    public void AnUnfinishedMeasurement_DrawsItsAnchorBeforeItsNextPoint()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { BlackBackground = true };
        var anchor = new Point3D(-20d, 0d, 0d);

        byte[] open = RenderOverlay(renderer, camera, config, [],
            pending: new ViewerMeasurement(ViewerMeasureMode.Distance, [anchor]));

        byte[] taken = RenderOverlay(renderer, camera, config,
            [Distance(anchor, new Point3D(20d, 0d, 0d))]);

        CountDrawn(open).Should().BeGreaterThan(0,
            "the anchor is drawn so the operator can see what everything is measured against");
        CountDifferences(open, taken).Should().BeGreaterThan(0,
            "the next point and the line to it are what taking it adds");
    }

    [Fact]
    public void AnAngleMeasurement_DrawsTheAngleAndBothArms()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { BlackBackground = true };
        var corner = new Point3D(0d, 0d, 0d);

        // The same corner as a distance over one arm and as an angle over two: the angle adds the second
        // arm and the angle written at the point in the middle.
        byte[] distance = RenderOverlay(renderer, camera, config,
            [Distance(new Point3D(-20d, 0d, 0d), corner)]);
        byte[] angle = RenderOverlay(renderer, camera, config,
            [Angle(new Point3D(-20d, 0d, 0d), corner, new Point3D(0d, 20d, 0d))]);

        CountDifferences(distance, angle).Should().BeGreaterThan(0,
            "an angle stands for the second arm and the angle read at the vertex");
    }

    [Fact]
    public void Measurement_OfTheSamePoints_IsTheSamePicture()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { BlackBackground = true };
        ViewerMeasurement[] measurement = [Distance(new Point3D(5d, 5d, 0d), new Point3D(-5d, 5d, 0d))];

        CountDifferences(
                RenderOverlay(renderer, camera, config, measurement),
                RenderOverlay(renderer, camera, config, measurement))
            .Should().Be(0, "the same state has to render the same way");
    }

    [Fact]
    public void PointerReadout_IsDrawnOnlyWhenThereIsOne()
    {
        var renderer = new ViewportDecorRenderer();
        var camera = new ViewerCamera();
        var config = new GCodeViewerConfig { BlackBackground = true };

        var readout = new ViewerPointerReadout(
            "X 1.000  Y 2.000  Z 0.000\nline 7  cut\nA  dX 3.000  dY 0.000  dZ 0.000   d 3.000",
            new Vector2(220f, 160f), new Vector2(200f, 150f));

        byte[] without = RenderOverlay(renderer, camera, config, []);
        byte[] with = RenderOverlay(renderer, camera, config, [], hover: readout);

        CountDifferences(without, with).Should().BeGreaterThan(0,
            "the readout, its marker and the line to the pointer must be drawn");
    }

    /// <summary>A distance measurement over two points of the path.</summary>
    private static ViewerMeasurement Distance(Point3D from, Point3D to) =>
        new(ViewerMeasureMode.Distance, [from, to]);

    /// <summary>An angle measurement over three points of the path, the middle one being the vertex.</summary>
    private static ViewerMeasurement Angle(Point3D from, Point3D vertex, Point3D to) =>
        new(ViewerMeasureMode.Angle, [from, vertex, to]);

    /// <summary>Render only the overlay pass — the measurements and the pointer readout — over a white pane.</summary>
    private static byte[] RenderOverlay(ViewportDecorRenderer renderer, ViewerCamera camera,
                                        IGCodeViewerConfig config, ViewerMeasurement[] measurements,
                                        ViewerMeasurement? pending = null, ViewerPointerReadout? hover = null)
    {
        int width = (int)Viewport.Width;
        int height = (int)Viewport.Height;

        var visual = new DrawingVisual();

        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            renderer.RenderOverlay(context, config, camera, Viewport, measurements, pending, hover, PixelsPerDip);
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        int stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);

        return pixels;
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
