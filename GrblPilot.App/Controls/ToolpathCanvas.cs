/*
 * ToolpathCanvas.cs - part of ioSender App (WPF)
 *
 * v0.04 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Numerics;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Features.Viewer;
using GrblPilot.App.Rendering;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.App.Controls;

/// <summary>
/// Draws a toolpath and lets the user look at it: <b>left drags pan, right drags rotate</b> (so does
/// the middle button), the wheel zooms about the pointer, and a middle double-click frames the part
/// (see <see cref="ViewerNavigation"/>).
/// </summary>
/// <remarks>
/// <para>
/// This is the view's input concern and the surface WPF is handed: the geometry, the camera and the
/// projection live in Core (<see cref="ViewerCamera"/>, <see cref="ToolpathProjector"/>), which drag
/// means what in <see cref="ViewerNavigation"/>, what is painted into which visual in
/// <see cref="ToolpathLayer"/>, and what the decorations look like in
/// <see cref="ViewportDecorRenderer"/>. The control turns them into pixels and hands its pointer events
/// over.
/// </para>
/// <para>
/// With the measurement on, the pointer is also a reading of the part: the point of the path under it is
/// named beside the cursor, and a left click that never turns into a drag takes that point as a
/// measurement point (see <see cref="ViewerMeasurePane.TrackPointer"/>).
/// </para>
/// </remarks>
public sealed class ToolpathCanvas : FrameworkElement
{
    /// <summary>How far a press may wander and still count as a click rather than as a drag.</summary>
    private const double ClickSlop = 3d;

    /// <summary>
    /// How often the pointer readout is taken while the path is being drawn with a stride. The frame
    /// then costs what a strided path costs, which the marker already pays several times a second; a
    /// hand on the mouse must not pay it a hundred times a second as well.
    /// </summary>
    private const int HoverIntervalMilliseconds = 50;

    private readonly ToolpathLayer _layer;
    private readonly ViewportDecorRenderer _decor = new();
    private readonly DispatcherTimer _settle = new();

    /// <summary>Gesture the held button is making, or <see cref="ViewerDrag.None"/> when none is.</summary>
    private ViewerDrag _drag;

    /// <summary>Button the gesture started with, so its release can be watched for.</summary>
    private MouseButton _dragButton;

    /// <summary>True while the gesture under way may still turn out to be a double click.</summary>
    private bool _maybeFrame;

    /// <summary>True while the gesture under way may still turn out to be a measurement click.</summary>
    private bool _maybeMeasure;

    /// <summary>Where the press landed; a double click must not have moved from it.</summary>
    private Point _pressPoint;

    /// <summary>Where the pointer last was, so the readout can be written beside it.</summary>
    private Point _pointer;

    /// <summary>When the pointer readout was last taken (see <see cref="HoverIntervalMilliseconds"/>).</summary>
    private long _hoverAt;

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

        // The path is drawn into visuals this element owns, so WPF keeps each one's rendering and a
        // repaint that is not about the path costs nothing.
        _layer = new ToolpathLayer(this);

        DragOver += OnDragOver;
        Drop += OnDrop;

        DataContextChanged += OnDataContextChanged;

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
    /// path on each change leaves the UI thread no room to answer anyone.
    /// The complete path comes back the moment none of them holds.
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

        // The warning about the machine's travel rides the corner readout: the corner is where the viewport
        // writes its words, and the two are read together.
        string readout = ViewportReadouts.Corner(viewModel) + ViewportReadouts.Warning(viewModel);

        // WPF's FormattedText needs the DPI scale, so the renderer is told it rather than guessing.
        _decor.Render(context, viewModel.Bounds, viewModel.Camera, viewport, viewModel.Config,
            viewModel.ToolMarker, readout,
            VisualTreeHelper.GetDpi(this).PixelsPerDip, viewModel.MachineEnvelope);

        if (!viewModel.HasToolpath)
            return;

        _layer.Draw(viewModel, viewport, IsPathStrided, InvalidateVisual);

        // Last, and into a visual of its own, so it is drawn over the path rather than under it. The
        // measurements are read only while the tool is on: the mode that put them there is what shows them.
        bool measuring = viewModel.Config.ShowMeasurement;

        IReadOnlyList<ViewerMeasurement> measurements =
            measuring ? viewModel.Measure.Measurements : Array.Empty<ViewerMeasurement>();

        _layer.DrawOverlay(_decor, viewModel.Config, viewModel.Camera, viewport, measurements,
            measuring ? viewModel.Measure.Pending : null,
            PointerReadout(viewModel), VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    /// <summary>What the pointer readout should say, or null when there is nothing to say.</summary>
    private ViewerPointerReadout? PointerReadout(GCodeViewerViewModel viewModel)
    {
        if (!viewModel.Config.ShowMeasurement || viewModel.Measure.Hover is not { } hit)
            return null;

        return new ViewerPointerReadout(ViewportReadouts.Pointer(viewModel),
            new Vector2((float)_pointer.X, (float)_pointer.Y), hit.Screen);
    }

    /// <inheritdoc />
    protected override int VisualChildrenCount => _layer.Count;

    /// <inheritdoc />
    protected override Visual GetVisualChild(int index) => _layer.At(index);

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

        // A left press that never turns into a drag is a click on the path: a measurement point while the
        // tool is on, and a move to the line under the pointer when the click carries Ctrl or is the second
        // of a double click. Which of them it was is decided where the press ends (see OnMouseUp), because
        // only there is the gesture known not to have wandered.
        _maybeMeasure = e.ChangedButton == MouseButton.Left;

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

        if (ViewModel is not { } viewModel)
            return;

        // Nothing is held: the pointer is only being pointed with, and the readout follows it.
        if (_drag == ViewerDrag.None)
        {
            FollowPointer(viewModel, e.GetPosition(this));
            return;
        }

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

        // Moving makes it a drag for good: whatever the click count said, this press is not a click —
        // and a measurement point taken by a click that wandered is a point the operator never aimed at.
        if ((_maybeFrame || _maybeMeasure) &&
            (Math.Abs(position.X - _pressPoint.X) > ClickSlop ||
             Math.Abs(position.Y - _pressPoint.Y) > ClickSlop))
        {
            _maybeFrame = false;
            _maybeMeasure = false;
        }

        MoveCamera(_drag, dx, dy);
    }

    /// <summary>
    /// Ask the view model what is under the pointer and repaint the readout over it, at most as often as
    /// a strided frame is worth paying for.
    /// </summary>
    private void FollowPointer(GCodeViewerViewModel viewModel, Point position)
    {
        _pointer = position;

        if (!viewModel.Config.ShowMeasurement)
        {
            viewModel.Measure.EndHover();
            return;
        }

        long now = Environment.TickCount64;

        if (IsPathStrided && now - _hoverAt < HoverIntervalMilliseconds)
            return;

        _hoverAt = now;

        viewModel.Measure.TrackPointer(new Vector2((float)position.X, (float)position.Y));
        InvalidateVisual();
    }

    /// <inheritdoc />
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);

        // The readout names a point of the path the pointer is over; with the pointer gone there is none.
        ViewModel?.Measure.EndHover();
    }

    /// <inheritdoc />
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key != Key.Escape || ViewModel is not { } viewModel || !viewModel.Config.ShowMeasurement)
            return;

        // Escape is the way back to no measurement; clicking again is the way to a different one.
        viewModel.Measure.ClearMeasurementCommand.Execute(null);
        e.Handled = true;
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
        bool clicked = _maybeMeasure;
        Point position = e.GetPosition(this);

        EndDrag();

        if (clicked)
        {
            var at = new Vector2((float)position.X, (float)position.Y);
            GCodeViewerViewModel? viewModel = ViewModel;

            // What the click asks for is the mouse map's to say, and the map is pinned in Core
            // (ViewerNavigationTests): Ctrl — or the second click of a double click — asks for the line under
            // the pointer, and anything else is a measurement point while the tool is on.
            ViewerClick click = ViewerNavigation.ClickFor(
                Keyboard.Modifiers.HasFlag(ModifierKeys.Control), e.ClickCount,
                viewModel is { Config.ShowMeasurement: true });

            if (click == ViewerClick.PickLine)
            {
                viewModel?.Measure.PickLine(at);
            }
            else if (click == ViewerClick.Measure && viewModel is not null)
            {
                // The path point under where the press landed is the point taken.
                viewModel.Measure.MarkMeasurementPoint(at);
                InvalidateVisual();
            }
        }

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
        _maybeMeasure = false;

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
