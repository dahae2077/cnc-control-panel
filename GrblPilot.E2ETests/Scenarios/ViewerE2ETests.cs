using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Avalonia.App.Rendering;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.E2ETests.Support;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// The 3D view has to show the loaded program, through the real app: the file is loaded the way
/// the File menu loads it, and the check is on rendered pixels — the canvas draws with Skia in
/// these tests, so an empty viewport is detectable.
/// </summary>
[Collection(E2ECollection.Name)]
public class ViewerE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    private static string WriteFixture(params string[] lines)
    {
        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-viewer-{Guid.NewGuid():N}.nc");
        File.WriteAllLines(path, lines);
        return path;
    }

    [AvaloniaFact]
    public void LoadingAFile_DrawsTheToolpathInTheViewport()
    {
        RunScenario("viewer-draws-the-loaded-toolpath", session =>
        {
            string path = WriteFixture(
                "G21 (mm)", "G90", "G17",
                "G0 X0 Y0 Z5",
                "G1 Z-1 F100",
                "G1 X20 Y0 F300",
                "G3 X20 Y20 R10",
                "G1 X0 Y0",
                "G0 Z5", "M2");

            try
            {
                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                GCodeViewerViewModel viewer = session.Main.GCodeViewer!;

                E2EInput.WaitFor(() => viewer.HasToolpath, DefaultTimeout)
                    .Should().BeTrue("the viewer must build the toolpath\n" + session.DumpState());

                viewer.CutCount.Should().BeGreaterThan(2, "the fixture cuts a line and an arc");

                var canvas = session.Window.Find<ToolpathCanvas>();
                canvas.Should().NotBeNull("the viewport must be on screen");
                canvas!.Bounds.Width.Should().BeGreaterThan(100);
                canvas.Bounds.Height.Should().BeGreaterThan(100);

                // Fitting only happens once the canvas has reported its size to the viewer: a
                // fitted camera ends up in the middle of the part.
                ((double)viewer.Camera.Target.X).Should().BeApproximately(
                    (viewer.Bounds.Min[0] + viewer.Bounds.Max[0]) / 2d, 1e-3,
                    "a fitted camera sits on the middle of the toolpath");
                ((double)viewer.Camera.Target.Y).Should().BeApproximately(
                    (viewer.Bounds.Min[1] + viewer.Bounds.Max[1]) / 2d, 1e-3);

                CountLinePixels(session, canvas).Should().BeGreaterThan(100,
                    "the toolpath must be drawn, not just loaded\n" + session.DumpState());
            }
            finally
            {
                File.Delete(path);
            }
        });
    }

    [AvaloniaFact]
    public void EnablingTheWorkEnvelope_ChangesWhatTheViewportDraws()
    {
        RunScenario("viewer-draws-the-work-envelope", session =>
        {
            string path = WriteFixture("G21", "G90", "G0 X0 Y0 Z5", "G1 X20 Y0 F300", "G0 Z5", "M2");

            try
            {
                GCodeViewerViewModel viewer = session.Main.GCodeViewer!;
                viewer.Config.ShowWorkEnvelope = false;

                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                E2EInput.WaitFor(() => viewer.HasToolpath, DefaultTimeout)
                    .Should().BeTrue("the toolpath must load first\n" + session.DumpState());

                var canvas = session.Window.Find<ToolpathCanvas>();
                canvas.Should().NotBeNull();

                // The travel limits reach the viewer the way the controller sends them.
                session.Services.GetRequiredService<IMachineState>()
                    .SetMaxTravel(new Point6D { X = 300d, Y = 200d, Z = 80d });

                viewer.HasMachineEnvelope.Should().BeTrue("the travel limits are known");

                int changed = PixelsChangedBy(session, canvas!,
                    () => viewer.Config.ShowWorkEnvelope = true);

                changed.Should().BeGreaterThan(100,
                    "the envelope must be drawn, not just enabled\n" + session.DumpState());
            }
            finally
            {
                File.Delete(path);
            }
        });
    }

    /// <summary>
    /// The simulator, like a real controller, answers a move when it is done with it and reports
    /// the position it reaches at the end - so a cut that takes fifteen seconds would leave the
    /// viewport showing a motionless tool for fifteen seconds. The viewer animates the move it
    /// has sent instead: this runs the real app and the real simulator and watches it happen.
    /// </summary>
    [AvaloniaFact]
    public void ASlowMove_IsShownTravelling_BeforeTheControllerAcknowledgesIt()
    {
        RunScenario("viewer-shows-a-slow-move-travelling", session =>
        {
            string path = WriteFixture("G21", "G90", "G0 X0 Y0 Z5", "G1 X50 Y0 F100", "G0 Z5", "M2");

            try
            {
                session.Connect(DefaultTimeout).Should().BeTrue(
                    "the job needs a connection\n" + session.DumpState());
                session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                    "the link must be live before the job starts\n" + session.DumpState());

                GCodeViewerViewModel viewer = session.Main.GCodeViewer!;

                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                E2EInput.WaitFor(() => viewer.HasToolpath, DefaultTimeout)
                    .Should().BeTrue("the toolpath must load first\n" + session.DumpState());

                var canvas = session.Window.Find<ToolpathCanvas>()!;

                // 50 mm at F100 takes half a minute, so the controller stays quiet for a while.
                _ = session.Job.StartJobCommand.ExecuteAsync(null);

                E2EInput.WaitFor(() => session.Job.State == JobState.Running, DefaultTimeout)
                    .Should().BeTrue("the job must start\n" + session.DumpState());

                E2EInput.WaitFor(() => viewer.ToolMarker.X > 0d, DefaultTimeout).Should().BeTrue(
                    "the slow move must be shown travelling while it is under way\n"
                    + session.DumpState());

                double travelling = viewer.ToolMarker.X;
                travelling.Should().BeLessThan(50d, "the move is still running");

                // The animation has to keep up with the move.
                E2EInput.PumpFor(TimeSpan.FromMilliseconds(700));

                viewer.ToolMarker.X.Should().BeGreaterThan(travelling,
                    $"the animation must keep up with the move (was {travelling:F3}, now " +
                    $"{viewer.ToolMarker.X:F3})\n" + session.DumpState());

                // What is *not* checked here: the pixels. While a job runs the harness cannot get
                // a fresh frame at all - a control that changes the view for certain (the work
                // envelope) changes nothing in the captured frame either. That the viewport draws
                // the marker where the view model puts it is pinned by
                // ViewportDecorRendererTests, and that the frame follows the view model by
                // ViewerE2ETests' envelope scenario.
                _ = session.Job.StopJobCommand.ExecuteAsync(null);
                E2EInput.WaitFor(() => session.Job.State == JobState.Idle, DefaultTimeout)
                    .Should().BeTrue("the job must stop\n" + session.DumpState());
            }
            finally
            {
                File.Delete(path);
            }
        });
    }

    /// <summary>
    /// The 3D / XY / XZ / YZ buttons are how the view is changed without a mouse gesture. They pass
    /// their view as a command parameter, which is a string in XAML: handing that string to a
    /// command that takes an int made every one of them fail to bind and left the button dead.
    /// </summary>
    [AvaloniaFact]
    public void TheViewModeButtons_AskForTheirView()
    {
        RunScenario("viewer-view-mode-buttons", session =>
        {
            string path = WriteFixture("G21", "G90", "G0 X0 Y0", "G1 X20 Y0 F300", "G0 Z5", "M2");

            try
            {
                GCodeViewerViewModel viewer = session.Main.GCodeViewer!;

                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                E2EInput.WaitFor(() => viewer.HasToolpath, DefaultTimeout)
                    .Should().BeTrue("the toolpath must load first\n" + session.DumpState());

                foreach ((string label, int mode) in new[]
                         {
                             ("XY", ViewerCamera.ModeXY),
                             ("XZ", ViewerCamera.ModeXZ),
                             ("YZ", ViewerCamera.ModeYZ),
                             ("3D", ViewerCamera.Mode3D)
                         })
                {
                    Button button = session.Window.FindAll<Button>()
                        .First(b => b.Content as string == label);

                    E2EInput.Click(session.Window, button);

                    E2EInput.WaitFor(() => viewer.Camera.ViewMode == mode, DefaultTimeout)
                        .Should().BeTrue(
                            $"the {label} button must ask for that view\n" + session.DumpState());
                }
            }
            finally
            {
                File.Delete(path);
            }
        });
    }

    /// <summary>
    /// The view cube is a control, not just a picture: clicking the side of it that faces away
    /// asks for that view. This drives the real input path in the real window, because the whole
    /// point of the widget is that the option it belongs to does something.
    /// </summary>
    [AvaloniaFact]
    public void ClickingTheViewCube_AsksForTheViewThatSideStandsFor()
    {
        RunScenario("viewer-clicking-the-view-cube", session =>
        {
            string path = WriteFixture("G21", "G90", "G0 X0 Y0 Z5", "G1 X20 Y0 F300", "G0 Z5", "M2");

            try
            {
                GCodeViewerViewModel viewer = session.Main.GCodeViewer!;
                viewer.Config.ShowViewCube = true;
                viewer.SetViewModeCommand.Execute(ViewerCamera.Mode3D);

                _ = session.Job.LoadFileCommand.ExecuteAsync(path);

                E2EInput.WaitFor(() => viewer.HasToolpath, DefaultTimeout)
                    .Should().BeTrue("the toolpath must load first\n" + session.DumpState());

                var found = session.Window.Find<ToolpathCanvas>();
                found.Should().NotBeNull("the viewport must be on screen");

                ToolpathCanvas canvas = found!;
                Point? topLeft = canvas.TranslatePoint(new Point(0, 0), session.Window);
                topLeft.Should().NotBeNull("the viewport must be attached to the window");

                Point origin = topLeft!.Value;

                ViewportDecorRenderer.TryGetCubeArea(
                    new ViewportSize(canvas.Bounds.Width, canvas.Bounds.Height),
                    out Vector2 centre, out double radius).Should().BeTrue(
                        "the viewport is big enough for the widget");

                // Seen from above, +X is screen right, so the right of the cube is the right view.
                E2EInput.ClickAt(session.Window,
                    new Point(origin.X + centre.X + radius * 0.75d, origin.Y + centre.Y));

                E2EInput.WaitFor(() => viewer.Camera.ViewMode == ViewerCamera.ModeYZ, DefaultTimeout)
                    .Should().BeTrue(
                        "clicking the side of the cube must ask for that view\n" + session.DumpState());

                // The middle of the cube is the face looking at the viewer: the free view.
                E2EInput.ClickAt(session.Window, new Point(origin.X + centre.X, origin.Y + centre.Y));

                E2EInput.WaitFor(() => viewer.Camera.ViewMode == ViewerCamera.Mode3D, DefaultTimeout)
                    .Should().BeTrue(
                        "clicking the middle of the cube must ask for the free view\n"
                        + session.DumpState());
            }
            finally
            {
                File.Delete(path);
            }
        });
    }

    /// <summary>
    /// Count the pixels inside the viewport that change when <paramref name="change"/> is applied:
    /// colour independent, so it can check a decoration with no distinctive colour.
    /// </summary>
    private static int PixelsChangedBy(E2ESession session, ToolpathCanvas canvas, Action change)
    {
        byte[] before = ReadViewportPixels(session, canvas, out PixelRect area);
        change();
        byte[] after = ReadViewportPixels(session, canvas, out _);

        if (before.Length == 0 || before.Length != after.Length)
            return 0;

        int changed = 0;

        for (int i = 0; i + 3 < before.Length; i += 4)
        {
            if (before[i] != after[i] || before[i + 1] != after[i + 1] || before[i + 2] != after[i + 2])
                changed++;
        }

        return changed;
    }

    /// <summary>Read the viewport's pixels out of a freshly rendered frame.</summary>
    private static byte[] ReadViewportPixels(E2ESession session, ToolpathCanvas canvas, out PixelRect area)
    {
        E2EInput.PumpFrame();

        using WriteableBitmap? frame = session.Window.CaptureRenderedFrame();

        if (frame is null || canvas.TranslatePoint(new Point(0, 0), session.Window) is not { } topLeft)
        {
            area = default;
            return [];
        }

        area = new PixelRect((int)topLeft.X, (int)topLeft.Y,
            (int)canvas.Bounds.Width, (int)canvas.Bounds.Height)
            .Intersect(new PixelRect(0, 0, frame.PixelSize.Width, frame.PixelSize.Height));

        var pixels = new byte[area.Width * area.Height * 4];

        using ILockedFramebuffer buffer = frame.Lock();

        for (int y = 0; y < area.Height; y++)
        {
            for (int x = 0; x < area.Width; x++)
            {
                int source = (area.Y + y) * buffer.RowBytes + (area.X + x) * 4;
                int target = (y * area.Width + x) * 4;

                for (int channel = 0; channel < 4; channel++)
                    pixels[target + channel] = Marshal.ReadByte(buffer.Address, source + channel);
            }
        }

        return pixels;
    }

    /// <summary>
    /// Count strongly coloured pixels inside the viewport: the cut lines are red on a light
    /// canvas, so a viewport that drew nothing has none.
    /// </summary>
    private static int CountLinePixels(E2ESession session, ToolpathCanvas canvas)
    {
        E2EInput.PumpFrame();

        using WriteableBitmap? frame = session.Window.CaptureRenderedFrame();

        if (frame is null)
            return 0;

        Point? origin = canvas.TranslatePoint(new Point(0, 0), session.Window);

        if (origin is not { } topLeft)
            return 0;

        var area = new PixelRect(
            (int)topLeft.X, (int)topLeft.Y,
            (int)canvas.Bounds.Width, (int)canvas.Bounds.Height);

        area = area.Intersect(new PixelRect(0, 0, frame.PixelSize.Width, frame.PixelSize.Height));

        int coloured = 0;

        using (ILockedFramebuffer buffer = frame.Lock())
        {
            for (int y = area.Y; y < area.Bottom; y++)
            {
                for (int x = area.X; x < area.Right; x++)
                {
                    int offset = y * buffer.RowBytes + x * 4;

                    // Channel order does not matter for "one channel is high, the others are not".
                    int first = Marshal.ReadByte(buffer.Address, offset);
                    int second = Marshal.ReadByte(buffer.Address, offset + 1);
                    int third = Marshal.ReadByte(buffer.Address, offset + 2);

                    int high = Math.Max(first, Math.Max(second, third));
                    int low = Math.Min(first, Math.Min(second, third));

                    if (high > 120 && low < 110)
                        coloured++;
                }
            }
        }

        return coloured;
    }
}
