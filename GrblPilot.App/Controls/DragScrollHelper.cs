/*
 * DragScrollHelper.cs - part of GrblPilot App (WPF)
 *
 * Touch- and mouse-friendly drag-to-scroll helper with:
 *  - 1:1 direct tracking while dragging,
 *  - directional axis locking (prevents unintended horizontal wobble on vertical swipes),
 *  - rolling-window release velocity estimation,
 *  - frame-rate-independent exponential inertia (CompositionTarget.Rendering).
 *
 * Intended for read-only NC code viewers on shop-floor touch monitors.
 */

using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace GrblPilot.App.Controls;

/// <summary>
/// Attaches smooth inertial drag-to-scroll behavior to a scrollable control while enabled (e.g. read-only mode).
/// </summary>
internal sealed class DragScrollHelper : IDisposable
{
    private const double DragThreshold = 6.0;
    private const double AxisLockRatio = 1.35;
    private const double SampleWindowSeconds = 0.10;
    private const double MaxReleaseIdleSeconds = 0.06;
    private const double MinVelocitySampleDt = 0.008;
    private const double MinFlickSpeed = 80.0;
    private const double MaxFlickSpeed = 4200.0;
    private const double StopSpeed = 12.0;
    private const double DecelerationRate = 4.2; // 1/s exponential damping — smooth HMI stop

    private enum AxisLock
    {
        None,
        Vertical,
        Horizontal,
        Both
    }

    private readonly struct Sample(double timeSeconds, Point position)
    {
        public double TimeSeconds { get; } = timeSeconds;
        public Point Position { get; } = position;
    }

    private readonly Control _target;
    private readonly Func<bool> _isEnabled;
    private readonly Func<double> _getHorizontalOffset;
    private readonly Func<double> _getVerticalOffset;
    private readonly Action<double> _setHorizontalOffset;
    private readonly Action<double> _setVerticalOffset;
    private readonly Action? _onUserTookHold;
    private readonly Action? _onDragStarted;
    private readonly Action? _updateIdleCursor;

    private readonly List<Sample> _samples = new(16);

    private bool _isDragPending;
    private bool _isDragging;
    private bool _isCoasting;
    private bool _disposed;
    private AxisLock _axisLock;

    private Point _dragStartPoint;
    private double _dragStartOffsetX;
    private double _dragStartOffsetY;

    private double _coastOffsetX;
    private double _coastOffsetY;
    private double _velocityX;
    private double _velocityY;
    private double _lastRenderTime;

    public DragScrollHelper(
        Control target,
        Func<bool> isEnabled,
        Func<double> getHorizontalOffset,
        Func<double> getVerticalOffset,
        Action<double> setHorizontalOffset,
        Action<double> setVerticalOffset,
        Action? onUserTookHold = null,
        Action? onDragStarted = null,
        Action? updateIdleCursor = null)
    {
        _target = target;
        _isEnabled = isEnabled;
        _getHorizontalOffset = getHorizontalOffset;
        _getVerticalOffset = getVerticalOffset;
        _setHorizontalOffset = setHorizontalOffset;
        _setVerticalOffset = setVerticalOffset;
        _onUserTookHold = onUserTookHold;
        _onDragStarted = onDragStarted;
        _updateIdleCursor = updateIdleCursor;

        _target.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnPreviewMouseLeftButtonDown), handledEventsToo: true);
        _target.AddHandler(UIElement.PreviewMouseMoveEvent, new MouseEventHandler(OnPreviewMouseMove), handledEventsToo: true);
        _target.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnPreviewMouseLeftButtonUp), handledEventsToo: true);
        _target.AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnPreviewMouseWheel), handledEventsToo: true);
        _target.LostMouseCapture += OnLostMouseCapture;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        Cancel();

        _target.RemoveHandler(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnPreviewMouseLeftButtonDown));
        _target.RemoveHandler(UIElement.PreviewMouseMoveEvent, new MouseEventHandler(OnPreviewMouseMove));
        _target.RemoveHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(OnPreviewMouseLeftButtonUp));
        _target.RemoveHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnPreviewMouseWheel));
        _target.LostMouseCapture -= OnLostMouseCapture;
    }

    /// <summary>Stops any active drag or inertia animation immediately.</summary>
    public void Cancel()
    {
        StopCoasting();
        EndDrag(releaseCapture: true);
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!_isEnabled() || e.ChangedButton != MouseButton.Left)
            return;

        if (IsInsideScrollBar(e.OriginalSource as DependencyObject))
            return;

        _onUserTookHold?.Invoke();

        bool wasCoasting = _isCoasting;
        StopCoasting();

        Point pos = e.GetPosition(_target);
        double now = GetTimestampSeconds();

        _isDragPending = true;
        _isDragging = false;
        _axisLock = AxisLock.None;
        _dragStartPoint = pos;
        _dragStartOffsetX = _getHorizontalOffset();
        _dragStartOffsetY = _getVerticalOffset();

        _samples.Clear();
        _samples.Add(new Sample(now, pos));

        // If the operator tapped just to catch/stop a moving list, swallow the click
        // so it doesn't accidentally jump the caret or select a random line.
        if (wasCoasting)
            e.Handled = true;
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDragPending)
            return;

        if (!_isEnabled() || e.LeftButton != MouseButtonState.Pressed)
        {
            EndDrag(releaseCapture: true);
            return;
        }

        Point current = e.GetPosition(_target);
        double now = GetTimestampSeconds();
        Vector delta = current - _dragStartPoint;

        if (!_isDragging)
        {
            if (Math.Abs(delta.X) < DragThreshold && Math.Abs(delta.Y) < DragThreshold)
                return;

            _isDragging = true;
            _axisLock = ChooseAxisLock(delta);
            _onDragStarted?.Invoke();
            _target.CaptureMouse();
            _target.Cursor = Cursors.ScrollAll;
        }

        RecordSample(now, current);

        double dx = _axisLock == AxisLock.Vertical ? 0.0 : delta.X;
        double dy = _axisLock == AxisLock.Horizontal ? 0.0 : delta.Y;

        _setHorizontalOffset(_dragStartOffsetX - dx);
        _setVerticalOffset(_dragStartOffsetY - dy);
        e.Handled = true;
    }

    private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isDragging)
        {
            _isDragPending = false;
            _samples.Clear();
            return;
        }

        double now = GetTimestampSeconds();
        var (vx, vy) = ComputeReleaseVelocity(now);

        if (_axisLock == AxisLock.Vertical)
            vx = 0.0;
        else if (_axisLock == AxisLock.Horizontal)
            vy = 0.0;

        EndDrag(releaseCapture: true);
        e.Handled = true;

        double speed = Math.Sqrt(vx * vx + vy * vy);
        if (speed >= MinFlickSpeed)
        {
            if (speed > MaxFlickSpeed)
            {
                double scale = MaxFlickSpeed / speed;
                vx *= scale;
                vy *= scale;
            }

            StartCoasting(vx, vy);
        }
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_isCoasting)
            StopCoasting();
    }

    private void OnLostMouseCapture(object sender, MouseEventArgs e)
    {
        // LostMouseCapture bubbles up from child elements (e.g. AvalonEdit's TextArea)
        // when we transfer capture to the host control. Only cancel if the host itself lost capture.
        if (_isDragging && !_target.IsMouseCaptured)
            EndDrag(releaseCapture: false);
    }

    private void EndDrag(bool releaseCapture)
    {
        bool wasDragging = _isDragging;
        _isDragPending = false;
        _isDragging = false;
        _samples.Clear();

        if (wasDragging)
        {
            _target.Cursor = null;
            _updateIdleCursor?.Invoke();

            if (releaseCapture && _target.IsMouseCaptured)
                _target.ReleaseMouseCapture();
        }
    }

    private void StartCoasting(double vx, double vy)
    {
        _velocityX = vx;
        _velocityY = vy;
        _coastOffsetX = _getHorizontalOffset();
        _coastOffsetY = _getVerticalOffset();
        _lastRenderTime = GetTimestampSeconds();

        if (!_isCoasting)
        {
            _isCoasting = true;
            CompositionTarget.Rendering += OnRendering;
        }
    }

    private void StopCoasting()
    {
        if (!_isCoasting)
            return;

        _isCoasting = false;
        _velocityX = 0.0;
        _velocityY = 0.0;
        CompositionTarget.Rendering -= OnRendering;
    }

    private void OnRendering(object? sender, EventArgs e)
    {
        if (!_isCoasting || !_isEnabled())
        {
            StopCoasting();
            return;
        }

        double now = GetTimestampSeconds();
        double dt = now - _lastRenderTime;
        _lastRenderTime = now;

        // Guard against duplicate callbacks in the same frame or stalls when resuming from background.
        if (dt <= 0.0)
            return;
        if (dt > 0.05)
            dt = 0.05;

        double decay = Math.Exp(-DecelerationRate * dt);
        double factor = (1.0 - decay) / DecelerationRate;

        double stepX = _velocityX * factor;
        double stepY = _velocityY * factor;

        _velocityX *= decay;
        _velocityY *= decay;

        double prevX = _getHorizontalOffset();
        double prevY = _getVerticalOffset();

        _coastOffsetX -= stepX;
        _coastOffsetY -= stepY;

        _setHorizontalOffset(_coastOffsetX);
        _setVerticalOffset(_coastOffsetY);

        double actualX = _getHorizontalOffset();
        double actualY = _getVerticalOffset();

        // Keep fractional accumulator clamped to actual scroll bounds once a wall is hit.
        if (Math.Abs(actualX - _coastOffsetX) > 1.5)
        {
            _coastOffsetX = actualX;
            _velocityX = 0.0;
        }
        if (Math.Abs(actualY - _coastOffsetY) > 1.5)
        {
            _coastOffsetY = actualY;
            _velocityY = 0.0;
        }

        double speed = Math.Sqrt(_velocityX * _velocityX + _velocityY * _velocityY);
        bool hitBothBounds = Math.Abs(actualX - prevX) < 0.01 && Math.Abs(actualY - prevY) < 0.01
                             && (Math.Abs(stepX) > 0.1 || Math.Abs(stepY) > 0.1);

        if (speed < StopSpeed || hitBothBounds)
            StopCoasting();
    }

    private void RecordSample(double now, Point position)
    {
        _samples.Add(new Sample(now, position));

        double cutoff = now - SampleWindowSeconds;
        int removeCount = 0;
        while (removeCount < _samples.Count - 2 && _samples[removeCount].TimeSeconds < cutoff)
            removeCount++;

        if (removeCount > 0)
            _samples.RemoveRange(0, removeCount);
    }

    private (double Vx, double Vy) ComputeReleaseVelocity(double now)
    {
        if (_samples.Count < 2)
            return (0.0, 0.0);

        Sample last = _samples[^1];
        if (now - last.TimeSeconds > MaxReleaseIdleSeconds)
            return (0.0, 0.0);

        Sample first = _samples[0];
        double dt = last.TimeSeconds - first.TimeSeconds;
        if (dt < MinVelocitySampleDt)
            return (0.0, 0.0);

        return ((last.Position.X - first.Position.X) / dt,
                (last.Position.Y - first.Position.Y) / dt);
    }

    private static AxisLock ChooseAxisLock(Vector delta)
    {
        double ax = Math.Abs(delta.X);
        double ay = Math.Abs(delta.Y);

        if (ay > ax * AxisLockRatio)
            return AxisLock.Vertical;
        if (ax > ay * AxisLockRatio)
            return AxisLock.Horizontal;

        return AxisLock.Both;
    }

    private bool IsInsideScrollBar(DependencyObject? source)
    {
        DependencyObject? current = source;
        while (current is not null && !ReferenceEquals(current, _target))
        {
            if (current is ScrollBar)
                return true;

            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }

        return false;
    }

    private static double GetTimestampSeconds() =>
        (double)Stopwatch.GetTimestamp() / Stopwatch.Frequency;
}
