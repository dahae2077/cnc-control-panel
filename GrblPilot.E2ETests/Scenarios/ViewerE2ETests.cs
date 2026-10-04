using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Machine;
using GrblPilot.E2ETests.Support;
using GrblPilot.UI.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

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
