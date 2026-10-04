using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using GrblPilot.Avalonia.App.Rendering;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.UI.Features.Viewer;

namespace GrblPilot.Avalonia.App.Controls;

/// <summary>
/// Draws a toolpath and lets the user look at it: orbit with the left button, pan with the
/// middle or right button, zoom with the wheel.
/// </summary>
/// <remarks>
/// This is the view's rendering and input concern, not business logic: the geometry, the camera
/// and the projection all live in Core (<see cref="ViewerCamera"/>,
/// <see cref="ToolpathProjector"/>). The control only turns them into pixels and gestures.
/// </remarks>
public sealed class ToolpathCanvas : Control
{
    private readonly ToolpathRenderer _toolpath = new();
    private readonly ViewportDecorRenderer _decor = new();

    private bool _isOrbiting;
    private bool _isPanning;

    /// <summary>True while the camera is moving: a large program is then drawn coarsely.</summary>
    private bool _moving;

    /// <summary>
    /// True while a large program cannot be drawn in full every frame: the camera is moving, the
    /// tool marker is animating along a move that has already been sent, or a job is running (its
    /// progress highlight changes on every line).
    /// </summary>
    /// <remarks>
    /// All three are drawn with a stride. A full redraw of a big toolpath costs tens of
    /// milliseconds, and during a job the marker and the highlight change many times a second —
    /// drawing the whole path on each change leaves the UI thread no room to answer anyone
    /// (docs/project-status.md §3.7). The complete path comes back the moment none of them holds.
    /// </remarks>
    public bool IsPathStrided =>
        _moving || (ViewModel is { } viewModel && (viewModel.IsToolMoving || viewModel.IsJobRunning));

    public ToolpathCanvas()
    {
        Focusable = true;
        DragDrop.SetAllowDrop(this, true);

        // Drag and drop arrives as routed events, not as overridable methods.
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);

        // A moving camera draws a large program coarsely; this timer is what redraws the complete
        // path once the camera has come to rest.
        _settle.Interval = TimeSpan.FromMilliseconds(200);
        _settle.Tick += OnSettleTick;
    }

    /// <summary>Raised when a file is dropped on the canvas, with its path.</summary>
    public event EventHandler<string>? FileDropped;

    private readonly DispatcherTimer _settle = new();

    private GCodeViewerViewModel? ViewModel => DataContext as GCodeViewerViewModel;

    private GCodeViewerViewModel? _observed;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        // Repaint when the snapshot, the progress or a viewer option changes.
        if (_observed != null)
        {
            _observed.PropertyChanged -= OnViewModelChanged;
            _observed.Config.PropertyChanged -= OnViewModelChanged;
        }

        _observed = ViewModel;

        if (_observed != null)
        {
            _observed.PropertyChanged += OnViewModelChanged;
            _observed.Config.PropertyChanged += OnViewModelChanged;
        }

        InvalidateVisual();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Size size = base.ArrangeOverride(finalSize);

        // Fitting needs the aspect ratio, and the control is the only one who knows it.
        ViewModel?.SetViewport(new ViewportSize(size.Width, size.Height));

        return size;
    }

    private void OnViewModelChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) =>
        InvalidateVisual();

    /// <summary>Ask for a repaint; called when the snapshot or the progress changed.</summary>
    public void Refresh() => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        GCodeViewerViewModel? viewModel = ViewModel;

        if (viewModel == null || viewModel.Config.BlackBackground)
            context.FillRectangle(new SolidColorBrush(Color.FromRgb(0x1E, 0x1E, 0x1E)), new Rect(Bounds.Size));
        else
            context.FillRectangle(Brushes.WhiteSmoke, new Rect(Bounds.Size));

        if (viewModel == null)
            return;

        var viewport = new ViewportSize(Bounds.Width, Bounds.Height);

        _decor.Render(context, viewModel.Bounds, viewModel.Camera, viewport, viewModel.Config,
            viewModel.ToolMarker, Readout(viewModel), viewModel.MachineEnvelope);

        if (viewModel.HasToolpath)
        {
            _toolpath.Render(context, viewModel.Geometry, viewModel.Camera, viewport,
                viewModel.Config, viewModel.ExecutedSegmentCount, IsPathStrided);
        }
    }

    /// <summary>Machine position and counters, shown over the lower left corner.</summary>
    /// <summary>
    /// The tool position and the counters, shown over the lower left corner. While a sent move is
    /// being animated the position is the estimate the viewport draws, marked with "~" so it is
    /// not mistaken for what the controller reported.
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

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        PointerPoint point = e.GetCurrentPoint(this);

        // The view cube is a control, not decoration: a click on it changes the view instead of
        // starting an orbit.
        if (point.Properties.IsLeftButtonPressed && TryClickViewCube(point.Position))
        {
            e.Handled = true;
            return;
        }

        _isOrbiting = point.Properties.IsLeftButtonPressed;
        _isPanning = point.Properties.IsMiddleButtonPressed || point.Properties.IsRightButtonPressed;

        if (_isOrbiting || _isPanning)
        {
            e.Pointer.Capture(this);
            Focus();
        }
    }

    /// <summary>
    /// Hand a click to the view cube. True when it landed on the cube and asked for a view, so the
    /// caller must not start an orbit with the same press.
    /// </summary>
    /// <remarks>
    /// The cube is drawn by the decor renderer, which owns its rectangle; this only maps a point in
    /// it to a view (<see cref="ViewCube.HitTest"/>) and asks the view model for it, so the choice
    /// is saved with the rest of the viewer settings.
    /// </remarks>
    private bool TryClickViewCube(Point position)
    {
        GCodeViewerViewModel? viewModel = ViewModel;

        if (viewModel == null || !viewModel.Config.ShowViewCube)
            return false;

        var viewport = new ViewportSize(Bounds.Width, Bounds.Height);

        if (!ViewportDecorRenderer.TryGetCubeArea(viewport, out Vector2 centre, out double radius))
            return false;

        var offset = new Vector2((float)(position.X - centre.X), (float)(position.Y - centre.Y));

        if (ViewCube.HitTest(viewModel.Camera, offset, radius) is not int viewMode)
            return false;

        viewModel.SetViewModeCommand.Execute(viewMode);

        return true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        GCodeViewerViewModel? viewModel = ViewModel;

        if (viewModel == null || (!_isOrbiting && !_isPanning))
            return;

        Point position = e.GetPosition(this);
        double dx = position.X - _lastPointer.X;
        double dy = position.Y - _lastPointer.Y;
        _lastPointer = position;

        if (_isOrbiting && !viewModel.Camera.IsPlaneLocked)
            viewModel.Camera.Orbit(dx, dy);
        else if (_isPanning)
            viewModel.Camera.Pan(dx, dy, new ViewportSize(Bounds.Width, Bounds.Height));

        BeginMove();
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);

        _isOrbiting = false;
        _isPanning = false;
        e.Pointer.Capture(null);

        // The drag is over, so the next frame draws the complete path.
        EndMove();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if (ViewModel is { } viewModel)
        {
            viewModel.Camera.Zoom(e.Delta.Y);
            BeginMove();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    /// <summary>
    /// Note that the camera is moving: a large program is then drawn with a stride, and the
    /// complete path is redrawn once the movement stops.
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

    private Point _lastPointer;

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _lastPointer = e.GetPosition(this);
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _isOrbiting = false;
        _isPanning = false;
    }

    /// <summary>Accept a GCode file dropped on the viewport.</summary>
    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.Data.Contains(DataFormats.Files)
            ? DragDropEffects.Copy
            : DragDropEffects.None;

    /// <summary>Hand a dropped file to whoever owns loading (see <see cref="FileDropped"/>).</summary>
    private void OnDrop(object? sender, DragEventArgs e)
    {
        var file = e.Data.GetFiles()?.FirstOrDefault();

        if (file is null)
            return;

        string? path = file.Path.LocalPath;

        if (string.IsNullOrWhiteSpace(path))
            return;

        e.Handled = true;
        FileDropped?.Invoke(this, path);
    }
}
