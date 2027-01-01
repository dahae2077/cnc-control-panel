using System.Windows;
using System.Windows.Media;

namespace GrblPilot.App.Controls;

/// <summary>
/// Applies a rounded <see cref="RectangleGeometry"/> clip to a <see cref="FrameworkElement"/>
/// because WPF's <see cref="UIElement.ClipToBounds"/> only clips to a rectangular box and lets
/// child backgrounds bleed through a parent <see cref="System.Windows.Controls.Border"/>'s
/// <c>CornerRadius</c>.
/// </summary>
public static class RoundedClip
{
    public static readonly DependencyProperty RadiusProperty =
        DependencyProperty.RegisterAttached(
            "Radius",
            typeof(double),
            typeof(RoundedClip),
            new PropertyMetadata(0.0, OnRadiusChanged));

    public static double GetRadius(DependencyObject element) =>
        (double)element.GetValue(RadiusProperty);

    public static void SetRadius(DependencyObject element, double value) =>
        element.SetValue(RadiusProperty, value);

    private static void OnRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement fe)
            return;

        fe.Loaded -= OnElementLayoutChanged;
        fe.SizeChanged -= OnElementLayoutChanged;

        if ((double)e.NewValue > 0)
        {
            fe.Loaded += OnElementLayoutChanged;
            fe.SizeChanged += OnElementLayoutChanged;
            UpdateClip(fe);
        }
        else
        {
            fe.Clip = null;
        }
    }

    private static void OnElementLayoutChanged(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe)
            UpdateClip(fe);
    }

    private static void UpdateClip(FrameworkElement fe)
    {
        double radius = GetRadius(fe);
        if (radius <= 0 || fe.ActualWidth <= 0 || fe.ActualHeight <= 0)
        {
            fe.Clip = null;
            return;
        }

        double r = Math.Min(radius, Math.Min(fe.ActualWidth, fe.ActualHeight) / 2.0);
        var rect = new Rect(0, 0, fe.ActualWidth, fe.ActualHeight);
        var geometry = new RectangleGeometry(rect, r, r);
        geometry.Freeze();
        fe.Clip = geometry;
    }
}
