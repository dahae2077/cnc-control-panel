using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using GrblPilot.UI.Features.Workspace;

namespace GrblPilot.App.Controls.Docking;

/// <summary>
/// Translucent Visual Studio–style 5-zone drop indicator overlay shown over a hovered
/// <see cref="TabControl"/> while dragging a widget tab.
/// </summary>
public sealed class DockDropOverlay : Window
{
    private const double ZoneSize = 44;
    private const double ZoneGap = 6;

    private readonly Canvas _canvas;
    private readonly Rectangle _previewRect;
    private readonly Dictionary<DockPosition, Border> _zones = new();
    private Rect _targetScreenRect;
    private DockPosition? _hoveredZone;

    public DockDropOverlay()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        IsHitTestVisible = false;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;

        _canvas = new Canvas();
        _previewRect = new Rectangle
        {
            Fill = ResolveBrush("DockOverlayFillBrush", Color.FromArgb(51, 59, 130, 246)),
            Stroke = ResolveBrush("DockOverlayStrokeBrush", Color.FromArgb(204, 96, 165, 250)),
            StrokeThickness = 2,
            RadiusX = 6,
            RadiusY = 6,
            Visibility = Visibility.Collapsed,
        };
        _canvas.Children.Add(_previewRect);

        CreateZone(DockPosition.CenterTab, "▣");
        CreateZone(DockPosition.Left, "◧");
        CreateZone(DockPosition.Right, "◨");
        CreateZone(DockPosition.Top, "⬒");
        CreateZone(DockPosition.Bottom, "⬓");

        Content = _canvas;
    }

    private void CreateZone(DockPosition position, string glyph)
    {
        var border = new Border
        {
            Width = ZoneSize,
            Height = ZoneSize,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1.5),
            BorderBrush = ResolveBrush("DockZoneBorderBrush", Color.FromArgb(230, 147, 197, 253)),
            Background = ResolveBrush("DockZoneBgBrush", Color.FromArgb(217, 20, 26, 33)),
            Child = new TextBlock
            {
                Text = glyph,
                FontSize = 21,
                Foreground = ResolveBrush("AppTextOnAccentBrush", Colors.White),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        _zones[position] = border;
        _canvas.Children.Add(border);
    }

    /// <summary>Positions the overlay over the given screen-coordinate target bounds.</summary>
    public void ShowOver(Rect targetScreenBounds)
    {
        _targetScreenRect = targetScreenBounds;
        Left = targetScreenBounds.Left;
        Top = targetScreenBounds.Top;
        Width = Math.Max(targetScreenBounds.Width, ZoneSize * 3 + ZoneGap * 4);
        Height = Math.Max(targetScreenBounds.Height, ZoneSize * 3 + ZoneGap * 4);

        double cx = Width / 2;
        double cy = Height / 2;

        PlaceZone(DockPosition.CenterTab, cx - ZoneSize / 2, cy - ZoneSize / 2);
        PlaceZone(DockPosition.Left, cx - ZoneSize * 1.5 - ZoneGap, cy - ZoneSize / 2);
        PlaceZone(DockPosition.Right, cx + ZoneSize * 0.5 + ZoneGap, cy - ZoneSize / 2);
        PlaceZone(DockPosition.Top, cx - ZoneSize / 2, cy - ZoneSize * 1.5 - ZoneGap);
        PlaceZone(DockPosition.Bottom, cx - ZoneSize / 2, cy + ZoneSize * 0.5 + ZoneGap);

        if (!IsVisible)
            Show();
    }

    private void PlaceZone(DockPosition pos, double left, double top)
    {
        Border b = _zones[pos];
        Canvas.SetLeft(b, left);
        Canvas.SetTop(b, top);
    }

    /// <summary>
    /// Updates the highlighted drop zone and preview rectangle for the given screen coordinate.
    /// Returns the matching <see cref="DockPosition"/>, or <c>null</c> when outside all zones.
    /// </summary>
    public DockPosition? UpdatePointer(Point screenPoint)
    {
        Point local = new(screenPoint.X - Left, screenPoint.Y - Top);
        DockPosition? hit = null;

        foreach (var (pos, border) in _zones)
        {
            double x = Canvas.GetLeft(border);
            double y = Canvas.GetTop(border);
            var rect = new Rect(x, y, border.Width, border.Height);
            if (rect.Contains(local))
            {
                hit = pos;
                break;
            }
        }

        if (hit != _hoveredZone)
        {
            _hoveredZone = hit;
            foreach (var (pos, border) in _zones)
            {
                border.Background = pos == hit
                    ? ResolveBrush("DockZoneActiveBgBrush", Color.FromArgb(235, 37, 99, 235))
                    : ResolveBrush("DockZoneBgBrush", Color.FromArgb(217, 20, 26, 33));
            }
            UpdatePreviewRect(hit);
        }

        return hit;
    }

    private static Brush ResolveBrush(string key, Color fallback) =>
        Application.Current?.TryFindResource(key) as Brush ?? new SolidColorBrush(fallback);

    private void UpdatePreviewRect(DockPosition? zone)
    {
        if (zone is null)
        {
            _previewRect.Visibility = Visibility.Collapsed;
            return;
        }

        double w = _targetScreenRect.Width;
        double h = _targetScreenRect.Height;
        Rect r = zone.Value switch
        {
            DockPosition.Left => new Rect(0, 0, w * 0.5, h),
            DockPosition.Right => new Rect(w * 0.5, 0, w * 0.5, h),
            DockPosition.Top => new Rect(0, 0, w, h * 0.5),
            DockPosition.Bottom => new Rect(0, h * 0.5, w, h * 0.5),
            _ => new Rect(0, 0, w, h),
        };

        Canvas.SetLeft(_previewRect, r.Left);
        Canvas.SetTop(_previewRect, r.Top);
        _previewRect.Width = Math.Max(0, r.Width);
        _previewRect.Height = Math.Max(0, r.Height);
        _previewRect.Visibility = Visibility.Visible;
    }
}
