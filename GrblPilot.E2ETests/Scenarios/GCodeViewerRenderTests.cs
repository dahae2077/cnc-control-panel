using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.E2ETests.Support;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.UI.Services;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// Injects GCode into the viewer and checks the frame it actually draws — not what the code meant
/// to draw. Geometry, projection and motion each have their own unit tests; these tie them
/// together: the program has to reach the pixels, and so has the animation.
/// </summary>
/// <remarks>
/// Rendered headless with real Skia and no window on the desktop, so nobody loses their focus
/// (AGENTS.md §UI 검증은 사용자 데스크톱을 침범하지 않는다).
/// </remarks>
[Collection(E2ECollection.Name)]
public class GCodeViewerRenderTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private sealed record Viewer(Window Window, ToolpathCanvas Canvas, GCodeViewerViewModel ViewModel,
                                 IJobRunner Jobs, IGrblProtocol Grbl);

    /// <summary>One rendered frame, with the size needed to walk its pixels.</summary>
    private sealed record Frame(byte[] Pixels, int Width, int Height);

    /// <summary>A real <see cref="ToolpathCanvas"/> bound to a viewer over a stand-in controller.</summary>
    private static Viewer ShowViewer()
    {
        var jobs = Substitute.For<IJobRunner>();
        var grbl = Substitute.For<IGrblProtocol>();

        var loader = new ViewerProgramLoader(
            () => new GCodeParser(new NGCExpr(new MachineStateView(new MachineState(), new WorkOffsetSource()))),
            new GCodeGeometryBuilder(() => new GCodeEmulator(), new WorkOffsetSource(),
                new MachineState()));

        var viewModel = new GCodeViewerViewModel(loader, jobs, grbl, Substitute.For<IMachineState>(),
            new ImmediateUiDispatcher(), new GCodeViewerConfig());

        var canvas = new ToolpathCanvas { DataContext = viewModel };
        var window = new Window
        {
            Content = canvas,
            Width = 400,
            Height = 300,
        };

        window.Show();
        E2EInput.PumpFrame();

        canvas.Bounds.Width.Should().BeGreaterThan(0, "the viewport has to be laid out to render");

        return new Viewer(window, canvas, viewModel, jobs, grbl);
    }

    private static bool WaitFor(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && watch.Elapsed < Timeout)
            Thread.Sleep(20);

        return condition();
    }

    [AvaloniaFact]
    public void AnInjectedProgram_IsDrawnIntoTheViewport()
    {
        Viewer viewer = ShowViewer();

        int withoutProgram = CountDrawnPixels(ReadFrame(viewer));

        // An L: a lead-in rapid to the part, then two cuts.
        viewer.ViewModel.RenderCommand.Execute(
            ["G21", "G90", "G0 X0 Y0 Z5", "G1 X40 F300", "G1 X40 Y30 F300"]);

        viewer.ViewModel.HasToolpath.Should().BeTrue("the injected program became a toolpath");
        viewer.ViewModel.SegmentCount.Should().BeGreaterThan(1);

        int withProgram = CountDrawnPixels(ReadFrame(viewer));

        (withProgram - withoutProgram).Should().BeGreaterThan(100,
            "the injected GCode has to reach the frame, not just the ViewModel");
    }

    [AvaloniaFact]
    public void AnInjectedArc_IsDrawnBulgingAwayFromItsChord()
    {
        Viewer viewer = ShowViewer();

        // A half circle from (0,0) to (40,0), bulging to y = +20: on screen it is not a flat line.
        viewer.ViewModel.RenderCommand.Execute(["G21", "G90", "G2 X40 Y0 I20 J0 F300"]);

        viewer.ViewModel.SegmentCount.Should().BeGreaterThan(4, "an arc is subdivided into segments");

        PixelRect drawn = DrawnBounds(ReadFrame(viewer));

        drawn.Width.Should().BeGreaterThan(0, "the arc is drawn");
        drawn.Height.Should().BeGreaterThan(drawn.Width / 4,
            "a bulging arc covers a good deal of height, not just the chord between its ends");
    }

    [AvaloniaFact]
    public void WhileAMoveIsBeingAnimated_TheFrameChanges()
    {
        Viewer viewer = ShowViewer();

        // 100 mm, then another 100 mm at 6000 mm/min: the second move takes a second, so the
        // marker is still travelling when the second frame is taken.
        viewer.ViewModel.RenderCommand.Execute(["G21", "G90", "G1 X100 F6000", "G1 X200 F6000"]);

        // The controller reports the tool where the first move left it.
        var report = new GrblStateReport { MachinePosition = new Point6D { X = 100d } };
        viewer.Grbl.StatusReportReceived += Raise.Event<EventHandler<GrblStateReport>>(viewer.Grbl, report);

        Frame still = ReadFrame(viewer);

        // The first line is acknowledged, so the second move starts travelling.
        viewer.Jobs.LineCompleted += Raise.Event<EventHandler<int>>(viewer.Jobs, 3);
        viewer.ViewModel.IsToolMoving.Should().BeTrue("the move is being animated");

        WaitFor(() => viewer.ViewModel.ToolMarker.X > 120d)
            .Should().BeTrue("the marker travels along the move");

        int differing = CountDifferingPixels(still, ReadFrame(viewer));

        differing.Should().BeGreaterThan(0,
            "the animation must show on the frame, not only in the ViewModel");

        viewer.ViewModel.ClearCommand.Execute(null);   // stop the animation the test started
    }

    [AvaloniaFact]
    public void ASmallInjectedProgram_IsDrawnInFull_EvenWhileTheMarkerAnimates()
    {
        Viewer viewer = ShowViewer();

        // Two short moves: a program inside the moving-frame budget is never drawn coarsely.
        viewer.ViewModel.RenderCommand.Execute(["G21", "G90", "G1 X20 F600", "G1 X40 F600"]);

        var report = new GrblStateReport { MachinePosition = new Point6D { X = 20d } };
        viewer.Grbl.StatusReportReceived += Raise.Event<EventHandler<GrblStateReport>>(viewer.Grbl, report);

        int complete = CountDrawnPixels(ReadFrame(viewer));

        viewer.Jobs.LineCompleted += Raise.Event<EventHandler<int>>(viewer.Jobs, 3);
        viewer.Canvas.IsPathStrided.Should().BeTrue("the marker is animating");

        int strided = CountDrawnPixels(ReadFrame(viewer));

        strided.Should().Be(complete,
            "a program that fits the budget is drawn in full even while the marker moves");

        viewer.ViewModel.ClearCommand.Execute(null);
    }

    // ── Frame helpers ───────────────────────────────────

    /// <summary>The pixels of a freshly rendered frame.</summary>
    private static Frame ReadFrame(Viewer viewer)
    {
        E2EInput.PumpFrame();

        using WriteableBitmap? frame = viewer.Window.CaptureRenderedFrame();

        frame.Should().NotBeNull("headless Skia has to produce a frame");

        int width = frame!.PixelSize.Width;
        int height = frame.PixelSize.Height;
        var pixels = new byte[width * height * 4];

        using ILockedFramebuffer buffer = frame.Lock();

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int source = y * buffer.RowBytes + x * 4;
                int target = (y * width + x) * 4;

                for (int channel = 0; channel < 4; channel++)
                    pixels[target + channel] = Marshal.ReadByte(buffer.Address, source + channel);
            }
        }

        return new Frame(pixels, width, height);
    }

    /// <summary>Pixels the canvas painted: the background is a light grey, the path is stroked dark.</summary>
    private static int CountDrawnPixels(Frame frame)
    {
        int drawn = 0;

        for (int i = 0; i + 3 < frame.Pixels.Length; i += 4)
        {
            if (IsDrawn(frame.Pixels, i))
                drawn++;
        }

        return drawn;
    }

    private static int CountDifferingPixels(Frame before, Frame after)
    {
        after.Width.Should().Be(before.Width, "both frames come from the same window");
        after.Height.Should().Be(before.Height, "both frames come from the same window");

        int differing = 0;

        for (int i = 0; i + 3 < before.Pixels.Length; i += 4)
        {
            if (Math.Abs(before.Pixels[i] - after.Pixels[i]) > 8
                || Math.Abs(before.Pixels[i + 1] - after.Pixels[i + 1]) > 8
                || Math.Abs(before.Pixels[i + 2] - after.Pixels[i + 2]) > 8)
                differing++;
        }

        return differing;
    }

    /// <summary>Bounding box of the pixels the canvas painted, in frame coordinates.</summary>
    private static PixelRect DrawnBounds(Frame frame)
    {
        int minX = frame.Width, minY = frame.Height, maxX = -1, maxY = -1;

        for (int y = 0; y < frame.Height; y++)
        {
            for (int x = 0; x < frame.Width; x++)
            {
                if (!IsDrawn(frame.Pixels, (y * frame.Width + x) * 4))
                    continue;

                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }

        return maxX < 0
            ? new PixelRect(0, 0, 0, 0)
            : new PixelRect(new PixelPoint(minX, minY), new PixelSize(maxX - minX + 1, maxY - minY + 1));
    }

    /// <summary>True when the pixel is painted: the canvas background is a light grey.</summary>
    private static bool IsDrawn(byte[] pixels, int index) =>
        pixels[index] < 200 || pixels[index + 1] < 200 || pixels[index + 2] < 200;
}
