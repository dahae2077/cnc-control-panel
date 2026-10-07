/*
 * ToolpathCanvas.cs - part of ioSender App (WPF)
 *
 * v0.03 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.Wpf.App.Rendering;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Wpf.App.Controls;

/// <summary>
/// Draws a toolpath and lets the user look at it: <b>left drags pan, right drags rotate</b> (so does
/// the middle button), the wheel zooms about the pointer, and a middle double-click frames the part
/// (see <see cref="ViewerNavigation"/>).
/// </summary>
/// <remarks>
/// This is the view's rendering and input concern, not business logic: the geometry, the camera and the
/// projection all live in Core (<see cref="ViewerCamera"/>, <see cref="ToolpathProjector"/>), and which
/// drag means what lives in <see cref="ViewerNavigation"/>. The control only turns them into pixels and
/// hands its pointer events over.
/// </remarks>
public sealed class ToolpathCanvas : FrameworkElement
{
    /// <summary>How far a press may wander and still count as a click rather than as a drag.</summary>
    private const double ClickSlop = 3d;

    private readonly ToolpathRenderer _toolpath = new();
    private readonly ViewportDecorRenderer _decor = new();
    private readonly DispatcherTimer _settle = new();

    /// <summary>Gesture the held button is making, or <see cref="ViewerDrag.None"/> when none is.</summary>
    private ViewerDrag _drag;

    /// <summary>Button the gesture started with, so its release can be watched for.</summary>
    private MouseButton _dragButton;

    /// <summary>True while the gesture under way may still turn out to be a double click.</summary>
    private bool _maybeFrame;

    /// <summary>Where the press landed; a double click must not have moved from it.</summary>
    private Point _pressPoint;

    /// <summary>True while the camera is moving: a large program is then drawn coarsely.</summary>
    private bool _moving;

    private Point _lastPointer;
    private GCodeViewerViewModel? _observed;

    public ToolpathCanvas()
    {
        Focusable = true;
        AllowDrop = true;

        // Everything drawn here is projected from wherever the camera happens to be looking, and that
        // is not always inside the pane: zooming in on a detail puts most of the part outside it, and
        // the machine can be parked away from the program. WPF does not clip an element's own drawing
        // to its layout bounds (measured — 51,600 pixels of a bare FrameworkElement's rectangle landed
        // outside it), so without this the path, the grid and the tool crosshair are painted over the
        // toolbar above the viewport and the program listing beside it.
        ClipToBounds = true;

        DragOver += OnDragOver;
        Drop += OnDrop;

        DataContextChanged += OnDataContextChanged;

        // The path is drawn into visuals this element owns, so WPF keeps each one's rendering and a
        // repaint that is not about the path costs nothing (see DrawToolpath).
        _pathVisuals = new VisualCollection(this);

        // A moving camera draws a large program coarsely; this timer is what redraws the complete path
        // once the camera has come to rest.
        _settle.Interval = TimeSpan.FromMilliseconds(200);
        _settle.Tick += OnSettleTick;
    }

    /// <summary>Raised when a file is dropped on the canvas, with its path.</summary>
    public event EventHandler<string>? FileDropped;

    /// <summary>
    /// True while a large program cannot be drawn in full every frame: the camera is moving, the tool
    /// marker is animating along a move that has already been sent, or a job is running (its progress
    /// highlight changes on every line).
    /// </summary>
    /// <remarks>
    /// All three are drawn with a stride. A full redraw of a big toolpath costs tens of milliseconds,
    /// and during a job the marker and the highlight change many times a second — drawing the whole
    /// path on each change leaves the UI thread no room to answer anyone
    /// (docs/project-status.md §3.7). The complete path comes back the moment none of them holds.
    /// </remarks>
    public bool IsPathStrided =>
        _moving || (ViewModel is { } viewModel && (viewModel.IsToolMoving || viewModel.IsJobRunning));

    private GCodeViewerViewModel? ViewModel => DataContext as GCodeViewerViewModel;

    /// <summary>
    /// Paints the background and the scene. WPF keeps what is drawn here, so a repaint only happens
    /// when something calls <see cref="UIElement.InvalidateVisual"/> — the same trigger set the
    /// Avalonia control used.
    /// </summary>
    protected override void OnRender(DrawingContext context)
    {
        base.OnRender(context);

        GCodeViewerViewModel? viewModel = ViewModel;

        // A filled rectangle over the whole element also makes it hit-testable everywhere, which is
        // what lets an empty viewport answer the pan and rotate gestures.
        Rect area = new(RenderSize);

        if (viewModel == null || viewModel.Config.BlackBackground)
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)), null, area);
        else
            context.DrawRectangle(Brushes.WhiteSmoke, null, area);

        if (viewModel == null)
            return;

        var viewport = new ViewportSize(ActualWidth, ActualHeight);

        // WPF's FormattedText needs the DPI scale, so the renderer is told it rather than guessing.
        _decor.Render(context, viewModel.Bounds, viewModel.Camera, viewport, viewModel.Config,
            viewModel.ToolMarker, Readout(viewModel), VisualTreeHelper.GetDpi(this).PixelsPerDip,
            viewModel.MachineEnvelope);

        if (viewModel.HasToolpath)
            DrawToolpath(viewModel, viewport);
    }

    /// <summary>The path, one visual per slice of it; see <see cref="DrawToolpath"/>.</summary>
    private readonly VisualCollection _pathVisuals;

    /// <summary>How many slices the complete path is painted in when one frame cannot hold it.</summary>
    private const int SliceCount = 16;

    /// <summary>What the painted path was drawn from, so any change to it starts the painting over.</summary>
    private (int Segments, int Executed, long Camera, int Width, int Height, bool Dark) _paintedPath;

    /// <summary>True once the visuals hold a complete painting of the path.</summary>
    private bool _pathPainted;

    /// <summary>How many slices of the complete path have been painted; one more each frame.</summary>
    private int _paintedSlices;

    /// <summary>
    /// Draw the path into the visuals this element owns: coarsely while the camera moves, and — once it
    /// has settled — the complete path in slices, one slice a frame.
    /// </summary>
    /// <remarks>
    /// WPF keeps what a visual was last drawn with, so a slice is paid for once and every later repaint
    /// composites it. The frame the camera settles on is the expensive one: the facing sample's complete
    /// path paints 137,000 px, about 150 ms (measured), and sixteen slices leave every frame around ten
    /// milliseconds while the whole path is there a quarter of a second later. That retention is what a
    /// running job needs too — while the marker moves and the highlight grows, the path visuals are not
    /// touched at all. A path that fits a moving frame's budget is drawn whole, in one slice, so nothing
    /// changes for a program that was never slow.
    /// </remarks>
    private void DrawToolpath(GCodeViewerViewModel viewModel, ViewportSize viewport)
    {
        (int Segments, int Executed, long Camera, int Width, int Height, bool Dark) signature = (
            viewModel.Geometry.SegmentCount, viewModel.ExecutedSegmentCount, CameraKey(viewModel),
            (int)viewport.Width, (int)viewport.Height, viewModel.Config.BlackBackground);

        // Slices are worth it only while the complete path does not fit one frame; a path that does is
        // drawn whole into the one visual.
        int wanted = IsPathStrided ||
                     ToolpathProjector.StrideForLength(viewModel.Geometry, viewModel.Camera, viewport,
                         ToolpathRenderer.MovingPixelBudget) > 1
            ? SliceCount
            : 1;

        if (_paintedPath != signature || _pathVisuals.Count != wanted)
        {
            _paintedPath = signature;
            _paintedSlices = 0;
            _pathPainted = false;

            if (_pathVisuals.Count != wanted)
            {
                _pathVisuals.Clear();

                for (int i = 0; i < wanted; i++)
                    _pathVisuals.Add(new DrawingVisual());
            }
        }

        if (IsPathStrided)
        {
            // The camera is moving, so whatever is painted is stale at once: the budgeted path goes into
            // the first visual and the others are emptied.
            _paintedSlices = 0;
            _pathPainted = false;
            Paint(viewModel, viewport, visual: 0, slice: 0, slices: 1, moving: true);

            for (int i = 1; i < _pathVisuals.Count; i++)
                Clear(i);

            return;
        }

        if (_pathPainted)
            return;

        Paint(viewModel, viewport, _paintedSlices, _paintedSlices, _pathVisuals.Count, moving: false);

        if (++_paintedSlices < _pathVisuals.Count)
        {
            // One slice a frame; the rest arrives on the next repaint.
            Dispatcher.BeginInvoke(DispatcherPriority.Render, () => InvalidateVisual());
        }
        else
        {
            _pathPainted = true;
        }
    }

    /// <summary>Paint one slice of the path into one of the visuals this element owns.</summary>
    private void Paint(GCodeViewerViewModel viewModel, ViewportSize viewport, int visual, int slice,
                       int slices, bool moving)
    {
        int count = viewModel.Geometry.SegmentCount;
        int from = moving ? 0 : (int)((long)count * slice / slices);
        int to = moving ? -1 : (int)((long)count * (slice + 1) / slices);

        using (DrawingContext context = ((DrawingVisual)_pathVisuals[visual]).RenderOpen())
        {
            _toolpath.Render(context, viewModel.Geometry, viewModel.Camera, viewport,
                viewModel.Config, viewModel.ExecutedSegmentCount, moving, from, to);
        }
    }

    /// <summary>Empty one of the path visuals.</summary>
    private void Clear(int visual) => ((DrawingVisual)_pathVisuals[visual]).RenderOpen().Close();

    /// <summary>The camera state a painted path depends on.</summary>
    private static long CameraKey(GCodeViewerViewModel viewModel)
    {
        ViewerCamera camera = viewModel.Camera;

        return BitConverter.DoubleToInt64Bits(camera.Yaw)
            ^ BitConverter.DoubleToInt64Bits(camera.Pitch)
            ^ BitConverter.DoubleToInt64Bits(camera.Distance)
            ^ BitConverter.DoubleToInt64Bits(camera.Target.X + camera.Target.Y * 3d + camera.Target.Z * 7d)
            ^ camera.ViewMode;
    }

    /// <inheritdoc />
    protected override int VisualChildrenCount => _pathVisuals.Count;

    /// <inheritdoc />
    protected override Visual GetVisualChild(int index) => _pathVisuals[index];

    /// <summary>
    /// The tool position and the counters, shown over the lower left corner. While a sent move is being
    /// animated the position is the estimate the viewport draws, marked with "~" so it is not mistaken
    /// for what the controller reported.
    /// </summary>
    private static string Readout(GCodeViewerViewModel viewModel)
    {
        Point3D reported = viewModel.ToolPosition;
        Point3D tool = viewModel.ToolMarker;

        bool estimated = tool.X != reported.X || tool.Y != reported.Y || tool.Z != reported.Z;

        string position = string.Format(CultureInfo.InvariantCulture,
            "{0}X {1:F3}  Y {2:F3}  Z {3:F3}", estimated ? "~" : string.Empty,
            tool.X, tool.Y, tool.Z);

        if (!viewModel.HasToolpath)
            return position;

        return string.Format(CultureInfo.InvariantCulture,
            "{0}\n{1} moves  (cut {2} / rapid {3} / retract {4})",
            position, viewModel.SegmentCount, viewModel.CutCount, viewModel.RapidCount,
            viewModel.RetractCount);
    }

    // ── Repaint triggers ────────────────────────────────

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        // Repaint when the snapshot, the progress or a viewer option changes.
        if (_observed is not null)
        {
            _observed.PropertyChanged -= OnViewModelChanged;
            _observed.Config.PropertyChanged -= OnViewModelChanged;
        }

        _observed = ViewModel;

        if (_observed is not null)
        {
            _observed.PropertyChanged += OnViewModelChanged;
            _observed.Config.PropertyChanged += OnViewModelChanged;
        }

        InvalidateVisual();
    }

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
        InvalidateVisual();

    /// <summary>Ask for a repaint; called when the snapshot or the progress changed.</summary>
    public void Refresh() => InvalidateVisual();

    /// <inheritdoc />
    protected override Size ArrangeOverride(Size finalSize)
    {
        Size size = base.ArrangeOverride(finalSize);

        // Fitting needs the aspect ratio, and the control is the only one who knows it.
        ViewModel?.SetViewport(new ViewportSize(size.Width, size.Height));

        return size;
    }

    // ── Gestures ────────────────────────────────────────

    /// <inheritdoc />
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);

        GCodeViewerViewModel? viewModel = ViewModel;

        if (viewModel == null)
            return;

        // The view cube is a control, not decoration: a click on it changes the view instead of
        // starting a pan.
        if (e.ChangedButton == MouseButton.Left && TryClickViewCube(e.GetPosition(this)))
        {
            e.Handled = true;
            return;
        }

        ViewerDrag drag = ViewerNavigation.DragFor(ButtonOf(e.ChangedButton));

        if (drag == ViewerDrag.None)
            return;

        _drag = drag;
        _dragButton = e.ChangedButton;

        // The drag is measured from where the press landed, not from wherever the pointer happened
        // to be when it last entered the pane.
        _pressPoint = e.GetPosition(this);
        _lastPointer = _pressPoint;

        // The second click of a middle-button double-click frames the part — but a drag outranks it:
        // the press still starts the gesture, and it only counts as a double-click if the pointer
        // never left the spot. Without that, a second attempt at a drag was swallowed by the frame,
        // and a frame of an already framed part looks like nothing happened at all — the gesture
        // read as dead.
        _maybeFrame = e.ChangedButton == MouseButton.Middle && e.ClickCount == 2;

        CaptureMouse();
        Focus();
    }

    /// <summary>
    /// Hand a click to the view cube. True when it landed on the cube and asked for a view, so the
    /// caller must not start a navigation drag with the same press.
    /// </summary>
    /// <remarks>
    /// The cube is drawn by the decor renderer, which owns its rectangle; this only maps a point in it
    /// to a view (<see cref="ViewCube.HitTest"/>) and asks the view model for it, so the choice is saved
    /// with the rest of the viewer settings.
    /// </remarks>
    private bool TryClickViewCube(Point position)
    {
        GCodeViewerViewModel? viewModel = ViewModel;

        if (viewModel == null || !viewModel.Config.ShowViewCube)
            return false;

        var viewport = new ViewportSize(ActualWidth, ActualHeight);

        if (!ViewportDecorRenderer.TryGetCubeArea(viewport, out Vector2 centre, out double radius))
            return false;

        var offset = new Vector2((float)(position.X - centre.X), (float)(position.Y - centre.Y));

        if (ViewCube.HitTest(viewModel.Camera, offset, radius) is not int viewMode)
            return false;

        viewModel.SetViewModeCommand.Execute(viewMode);

        return true;
    }

    /// <summary>Mouse button the WPF event names, as the navigation map knows it.</summary>
    private static ViewerButton ButtonOf(MouseButton button) => button switch
    {
        MouseButton.Middle => ViewerButton.Middle,
        MouseButton.Right => ViewerButton.Right,
        _ => ViewerButton.Left
    };

    /// <summary>True while the button that started the gesture is still down.</summary>
    private bool IsStillHeld(MouseEventArgs e) => _dragButton switch
    {
        MouseButton.Left => e.LeftButton == MouseButtonState.Pressed,
        MouseButton.Right => e.RightButton == MouseButtonState.Pressed,
        MouseButton.Middle => e.MiddleButton == MouseButtonState.Pressed,
        _ => false
    };

    /// <inheritdoc />
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (ViewModel is null || _drag == ViewerDrag.None)
            return;

        // A drag whose button is no longer down must not keep steering the view. A release the canvas
        // never saw — the capture taken away, the button let go over another window — otherwise left
        // the camera following the pointer with nothing held at all.
        if (!IsStillHeld(e))
        {
            EndDrag();
            return;
        }

        Point position = e.GetPosition(this);
        double dx = position.X - _lastPointer.X;
        double dy = position.Y - _lastPointer.Y;
        _lastPointer = position;

        // Moving makes it a drag for good: whatever the click count said, this press is not a click.
        if (_maybeFrame && (Math.Abs(position.X - _pressPoint.X) > ClickSlop ||
                            Math.Abs(position.Y - _pressPoint.Y) > ClickSlop))
        {
            _maybeFrame = false;
        }

        MoveCamera(_drag, dx, dy);
    }

    /// <summary>
    /// Move the camera the way a drag of <paramref name="dxPixels"/>, <paramref name="dyPixels"/>
    /// pixels would, and redraw.
    /// </summary>
    /// <remarks>
    /// The one way the camera is moved by hand: the control's own pointer handling goes through it, and
    /// so does anything that has to exercise a <em>moving</em> frame — the viewer harness turns the
    /// camera with it to measure the rate. That a frame is moving is what decides whether a large
    /// program is drawn with a stride, so a caller moving the camera around this door would draw the
    /// complete path on every frame and measure a cost no drag ever pays.
    /// </remarks>
    public void MoveCamera(ViewerDrag drag, double dxPixels, double dyPixels)
    {
        if (ViewModel is not { } viewModel || drag == ViewerDrag.None)
            return;

        viewModel.Navigate(drag, dxPixels, dyPixels);

        BeginMove();
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);

        bool frame = _maybeFrame;
        EndDrag();

        if (!frame)
            return;

        // A middle double-click that never moved frames the part, the way the toolbar's Fit does.
        ViewModel?.FitToViewCommand.Execute(null);
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);

        // The gesture is over however the capture ended; this also runs for our own release.
        EndDrag();
    }

    /// <inheritdoc />
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);

        if (ViewModel is not { } viewModel)
            return;

        // The event reports the wheel in 120 units per notch and the camera counts in notches —
        // handing over the raw delta made a single click of the wheel a hundred and twenty of them
        // (see ViewerNavigation.WheelNotches).
        Point pointer = e.GetPosition(this);

        viewModel.ZoomAtPointer(
            ViewerNavigation.WheelNotches(e.Delta),
            new Vector2((float)pointer.X, (float)pointer.Y));

        BeginMove();
        InvalidateVisual();
        e.Handled = true;
    }

    /// <summary>Stop following the pointer, whatever ended the drag, and redraw in full.</summary>
    private void EndDrag()
    {
        _maybeFrame = false;

        if (_drag == ViewerDrag.None)
            return;

        _drag = ViewerDrag.None;
        ReleaseMouseCapture();

        // The drag is over, so the next frame draws the complete path.
        EndMove();
    }

    /// <summary>
    /// Note that the camera is moving: a large program is then drawn with a stride, and the complete
    /// path is redrawn once the movement stops.
    /// </summary>
    private void BeginMove()
    {
        _moving = true;
        _settle.Stop();
        _settle.Start();
    }

    /// <summary>The camera stopped moving (drag ended, or nothing came after a zoom).</summary>
    private void EndMove()
    {
        _settle.Stop();
        _moving = false;
        InvalidateVisual();
    }

    private void OnSettleTick(object? sender, EventArgs e) => EndMove();

    // ── Drag & drop ─────────────────────────────────────

    /// <summary>Accept a GCode file dropped on the viewport.</summary>
    private void OnDragOver(object sender, DragEventArgs e) =>
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;

    /// <summary>Hand a dropped file to whoever owns loading (see <see cref="FileDropped"/>).</summary>
    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files)
            return;

        string path = files[0];

        if (string.IsNullOrWhiteSpace(path))
            return;

        e.Handled = true;
        FileDropped?.Invoke(this, path);
    }
}
