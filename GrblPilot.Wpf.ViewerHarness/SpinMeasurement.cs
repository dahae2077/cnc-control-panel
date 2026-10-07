/*
 * SpinMeasurement.cs - part of the GrblPilot viewer harness
 *
 * --spin: turn the camera a little on every frame for a few seconds and report the frame rate.
 * Rotating is the gesture the ordinary frame meter cannot price, because a window only paints when
 * something invalidates it; this moves the camera the way the control's pointer handling does, so the
 * window repaints every frame and the reported rate is the cost of that repaint.
 *
 * v0.03 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Wpf.App.Controls;

namespace GrblPilot.Wpf.ViewerHarness;

/// <summary>
/// The <c>--spin</c> measurement: inject a program, put the camera where the question is about, turn it
/// every frame, and report what frame rate that came to.
/// </summary>
/// <remarks>
/// The production canvas and view model run unchanged and the camera is moved through
/// <see cref="ToolpathCanvas.MoveCamera"/> — the same call the control's own pointer handling makes.
/// That is the point: only a <em>moving</em> frame is drawn with a stride, so a measurement that moved
/// the camera some other way would price the complete path instead.
/// </remarks>
internal sealed class SpinMeasurement
{
    private const int DefaultLines = 50_000;
    private const int DefaultSeconds = 10;

    /// <summary>Pointer travel per frame, in pixels: a slow turn of the part, a full one in ~10 s.</summary>
    private const double PixelsPerFrame = 3d;

    /// <summary>
    /// How far to tip the part off the top view before turning it, in pixels of drag. The view starts
    /// looking straight down, where a turn about the vertical axis is a turntable seen edge-on and
    /// shows none of the shape; the tilt is what a rotated view costs to draw.
    /// </summary>
    private const double TiltPixels = -175d;

    /// <summary>Zoom one wheel notch asks the camera for (the camera's own factor).</summary>
    private const double ZoomPerNotch = 1.1d;

    private readonly int _lines;
    private readonly int _seconds;
    private readonly double _zoom;
    private readonly string? _file;

    private ViewerHarnessViewModel? _viewModel;
    private Window? _window;
    private ToolpathCanvas? _canvas;
    private DispatcherTimer? _stop;
    private bool _started;

    private SpinMeasurement(string? file, int lines, int seconds, double zoom)
    {
        _file = file;
        _lines = lines;
        _seconds = seconds;
        _zoom = zoom;
    }

    /// <summary>
    /// Reads <c>--spin[=program][:seconds][:zoom]</c>, or <c>null</c> when the harness was started for
    /// interactive use.
    /// </summary>
    /// <remarks>
    /// The program is a GCode file to inject when the first part names one that exists (the case that
    /// matters is the operator's own file), and otherwise that many generated lines. The zoom is there
    /// because zooming in and turning is the case an operator reports as the worst one, and it is not
    /// the same measurement as turning at the fitted view: what the camera has to draw, and how far off
    /// the pane it reaches, both change with it.
    /// </remarks>
    public static SpinMeasurement? Parse(string[] args)
    {
        string? option = args.FirstOrDefault(a => a.StartsWith("--spin", StringComparison.Ordinal));

        if (option is null)
            return null;

        string[] parts = Parts(option.Split('=', 2).ElementAtOrDefault(1));
        string? program = parts.ElementAtOrDefault(0);

        if (!string.IsNullOrWhiteSpace(program) && File.Exists(program))
            return new SpinMeasurement(program, 0, ParseNumber(parts.ElementAtOrDefault(1), DefaultSeconds),
                ParseNumber(parts.ElementAtOrDefault(2), 1));

        return new SpinMeasurement(null, ParseNumber(program, DefaultLines),
            ParseNumber(parts.ElementAtOrDefault(1), DefaultSeconds),
            ParseNumber(parts.ElementAtOrDefault(2), 1));
    }

    /// <summary>
    /// The value split into program, seconds and zoom.
    /// </summary>
    /// <remarks>
    /// <c>;</c> separates the three, because a Windows path has a colon of its own; the <c>:</c> form
    /// (<c>50000:12</c>) is kept for a generated program, where the first part is a number and cannot be
    /// a path.
    /// </remarks>
    private static string[] Parts(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return [];

        if (value.Contains(';'))
            return value.Split(';');

        string[] parts = value.Split(':');

        return parts.Length > 0 && int.TryParse(parts[0], out _) ? parts : [value];
    }

    /// <summary>Inject the program and start turning the camera on every painted frame.</summary>
    public void Start(Window window, ViewerHarnessViewModel viewModel)
    {
        _window = window;
        _viewModel = viewModel;

        // What a rotation costs is the path plus what hangs around it, so the decorations can be turned
        // off to price the path on its own (GRBLPILOT_SPIN_QUIET=1, the same env-var convention as the
        // UI suite's artifacts).
        if (Environment.GetEnvironmentVariable("GRBLPILOT_SPIN_QUIET") == "1")
        {
            IGCodeViewerConfig config = viewModel.Viewer.Config;
            config.ShowGrid = false;
            config.ShowAxes = false;
            config.ShowBoundingBox = false;
            config.ShowWorkEnvelope = false;
            config.ShowCoordinateSystem = false;
            config.ShowViewCube = false;
            config.ShowTextOverlay = false;
        }

        // A program to draw, but no job: what is measured is the rotation, and a running job would add
        // its own progress repaints on top of it.
        if (_file is { } path)
        {
            viewModel.GcodeText = File.ReadAllText(path);
            viewModel.InjectCommand.Execute(null);
        }
        else
        {
            viewModel.GenerateCommand.Execute(_lines);
        }

        CompositionTarget.Rendering += OnFrame;
    }

    /// <summary>
    /// One painted frame. The first frames are spent waiting for the program's toolpath to be built —
    /// the clock starts when there is something to turn, so the report is not diluted by the load.
    /// </summary>
    private void OnFrame(object? sender, EventArgs e)
    {
        if (_viewModel is not { } viewModel)
            return;

        if (!_started)
        {
            if (!viewModel.Viewer.HasToolpath)
                return;

            _canvas = FindCanvas(_window!);

            if (_canvas is null)
            {
                Finish("viewer harness: spin — the toolpath canvas was not found.");
                return;
            }

            _canvas.MoveCamera(ViewerDrag.Rotate, 0d, TiltPixels);

            if (_zoom != 1d)
                viewModel.Viewer.Camera.Zoom(Math.Log(_zoom) / Math.Log(ZoomPerNotch));

            viewModel.ResetFrameStatistics();
            _started = true;

            _stop = new DispatcherTimer(TimeSpan.FromSeconds(_seconds), DispatcherPriority.Background,
                OnStop, Dispatcher.CurrentDispatcher);
            _stop.Start();
        }

        _canvas!.MoveCamera(ViewerDrag.Rotate, PixelsPerFrame, 0d);
    }

    private void OnStop(object? sender, EventArgs e)
    {
        if (_viewModel is not { } viewModel)
            return;

        ViewerCamera camera = viewModel.Viewer.Camera;

        Finish(
            $"viewer harness: spin {Source}, {_seconds} s, zoom {_zoom:N0}x — " +
            $"segments {viewModel.Viewer.SegmentCount:N0}, " +
            $"FPS average {viewModel.AverageFramesPerSecond:F1}, " +
            $"minimum {viewModel.MinimumFramesPerSecond:F1}, " +
            $"last {viewModel.FramesPerSecond:F1}, " +
            $"frames {viewModel.FrameCount:N0}, " +
            $"turned to yaw {camera.Yaw * 180d / Math.PI:F0}° pitch {camera.Pitch * 180d / Math.PI:F0}°");
    }

    /// <summary>What was turned: the file that was injected, or how many lines were generated.</summary>
    private string Source => _file is null ? $"{_lines:N0} lines" : Path.GetFileName(_file);

    /// <summary>Stop turning, report, and close the harness.</summary>
    private void Finish(string report)
    {
        CompositionTarget.Rendering -= OnFrame;
        _stop?.Stop();

        AttachConsole(AttachParentProcess);
        Console.WriteLine(report);
        Console.Out.Flush();

        File.WriteAllText(
            Path.Combine(Path.GetTempPath(), "grblpilot-viewer-spin.txt"), report);

        Application.Current?.Shutdown();
    }

    /// <summary>The toolpath canvas anywhere under <paramref name="root"/>, or null.</summary>
    private static ToolpathCanvas? FindCanvas(DependencyObject root)
    {
        if (root is ToolpathCanvas canvas)
            return canvas;

        int count = VisualTreeHelper.GetChildrenCount(root);

        for (int i = 0; i < count; i++)
        {
            if (FindCanvas(VisualTreeHelper.GetChild(root, i)) is { } found)
                return found;
        }

        return null;
    }

    private static int ParseNumber(string? text, int fallback) =>
        int.TryParse(text, out int value) && value > 0 ? value : fallback;

    private const int AttachParentProcess = -1;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int processId);
}
