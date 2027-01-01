using System.Windows;
using System.Windows.Controls;

namespace GrblPilot.App.Controls;

/// <summary>
/// Centers each child horizontally directly under the corresponding evenly-spaced
/// tick center of a <see cref="Slider"/> (accounting for the thumb width).
/// </summary>
public class SliderTickLabelPanel : Panel
{
    public static readonly DependencyProperty ThumbWidthProperty =
        DependencyProperty.Register(
            nameof(ThumbWidth),
            typeof(double),
            typeof(SliderTickLabelPanel),
            new FrameworkPropertyMetadata(22.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    public static readonly DependencyProperty PositionProperty =
        DependencyProperty.RegisterAttached(
            "Position",
            typeof(double),
            typeof(SliderTickLabelPanel),
            new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsParentArrange));

    public static double GetPosition(DependencyObject obj) => (double)obj.GetValue(PositionProperty);
    public static void SetPosition(DependencyObject obj, double value) => obj.SetValue(PositionProperty, value);

    public double ThumbWidth
    {
        get => (double)GetValue(ThumbWidthProperty);
        set => SetValue(ThumbWidthProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var maxHeight = 0.0;
        var infinite = new Size(double.PositiveInfinity, availableSize.Height);
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(infinite);
            if (child.DesiredSize.Height > maxHeight)
                maxHeight = child.DesiredSize.Height;
        }

        var width = double.IsInfinity(availableSize.Width) ? 0.0 : availableSize.Width;
        return new Size(width, maxHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var count = InternalChildren.Count;
        if (count == 0)
            return finalSize;

        var halfThumb = ThumbWidth * 0.5;
        var usable = Math.Max(0.0, finalSize.Width - ThumbWidth);

        var lefts = new double[count];
        for (var i = 0; i < count; i++)
        {
            var child = InternalChildren[i];
            var size = child.DesiredSize;
            var pos = GetPosition(child);
            var centerX = !double.IsNaN(pos)
                ? halfThumb + usable * Math.Clamp(pos, 0.0, 1.0)
                : count == 1
                    ? finalSize.Width * 0.5
                    : halfThumb + usable * i / (count - 1);
            lefts[i] = centerX - size.Width * 0.5;
        }

        // Keep adjacent explicitly-positioned labels from overlapping (e.g. 3,000 next to the custom icon).
        const double minGap = 6.0;
        for (var i = count - 2; i >= 0; i--)
        {
            var child = InternalChildren[i];
            if (double.IsNaN(GetPosition(child)))
                continue;
            var maxLeft = lefts[i + 1] - minGap - child.DesiredSize.Width;
            if (lefts[i] > maxLeft)
                lefts[i] = maxLeft;
        }

        for (var i = 0; i < count; i++)
        {
            var child = InternalChildren[i];
            var size = child.DesiredSize;
            var y = (finalSize.Height - size.Height) * 0.5;
            child.Arrange(new Rect(lefts[i], y, size.Width, size.Height));
        }

        return finalSize;
    }
}
