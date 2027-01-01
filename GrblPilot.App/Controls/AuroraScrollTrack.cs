using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace GrblPilot.App.Controls;

/// <summary>
/// A WPF <see cref="Track"/> that enforces a touch-friendly minimum thumb length without clipping.
/// Standard WPF <c>Track</c> clamps the thumb only to half a system scrollbar button (~8.5px) and
/// applies a layout clip when <c>Thumb.MinHeight</c>/<c>MinWidth</c> exceeds that proportional size.
/// </summary>
public sealed class AuroraScrollTrack : Track
{
    public static readonly DependencyProperty MinThumbLengthProperty =
        DependencyProperty.Register(
            nameof(MinThumbLength),
            typeof(double),
            typeof(AuroraScrollTrack),
            new FrameworkPropertyMetadata(48.0, FrameworkPropertyMetadataOptions.AffectsArrange));

    public double MinThumbLength
    {
        get => (double)GetValue(MinThumbLengthProperty);
        set => SetValue(MinThumbLengthProperty, value);
    }

    private double _trackLength;
    private double _thumbLength;

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        // Let base arrange everything first so internal track parts stay initialized.
        var result = base.ArrangeOverride(arrangeSize);

        var isVertical = Orientation == Orientation.Vertical;
        var total = isVertical ? arrangeSize.Height : arrangeSize.Width;
        var cross = isVertical ? arrangeSize.Width : arrangeSize.Height;

        _trackLength = total;

        var range = Maximum - Minimum;
        if (total <= 0 || range <= 0)
        {
            _thumbLength = total;
            return result;
        }

        var viewport = double.IsNaN(ViewportSize) || ViewportSize < 0 ? 0 : ViewportSize;
        var proportional = viewport > 0
            ? total * viewport / (range + viewport)
            : MinThumbLength;

        var thumbLen = Math.Clamp(proportional, Math.Min(MinThumbLength, total), total);
        _thumbLength = thumbLen;

        var ratio = Math.Clamp((Value - Minimum) / range, 0.0, 1.0);
        var available = total - thumbLen;
        var offset = isVertical
            ? (IsDirectionReversed ? available * ratio : available * (1.0 - ratio))
            : (IsDirectionReversed ? available * (1.0 - ratio) : available * ratio);

        if (isVertical)
        {
            var topLen = Math.Max(0, offset);
            var bottomStart = offset + thumbLen;
            var bottomLen = Math.Max(0, total - bottomStart);

            if (IsDirectionReversed)
            {
                DecreaseRepeatButton?.Arrange(new Rect(0, 0, cross, topLen));
                Thumb?.Arrange(new Rect(0, offset, cross, thumbLen));
                IncreaseRepeatButton?.Arrange(new Rect(0, bottomStart, cross, bottomLen));
            }
            else
            {
                IncreaseRepeatButton?.Arrange(new Rect(0, 0, cross, topLen));
                Thumb?.Arrange(new Rect(0, offset, cross, thumbLen));
                DecreaseRepeatButton?.Arrange(new Rect(0, bottomStart, cross, bottomLen));
            }
        }
        else
        {
            var leftLen = Math.Max(0, offset);
            var rightStart = offset + thumbLen;
            var rightLen = Math.Max(0, total - rightStart);

            if (IsDirectionReversed)
            {
                IncreaseRepeatButton?.Arrange(new Rect(0, 0, leftLen, cross));
                Thumb?.Arrange(new Rect(offset, 0, thumbLen, cross));
                DecreaseRepeatButton?.Arrange(new Rect(rightStart, 0, rightLen, cross));
            }
            else
            {
                DecreaseRepeatButton?.Arrange(new Rect(0, 0, leftLen, cross));
                Thumb?.Arrange(new Rect(offset, 0, thumbLen, cross));
                IncreaseRepeatButton?.Arrange(new Rect(rightStart, 0, rightLen, cross));
            }
        }

        return result;
    }

    public override double ValueFromDistance(double horizontal, double vertical)
    {
        var range = Maximum - Minimum;
        var available = _trackLength - _thumbLength;
        if (range <= 0 || available <= 0)
            return 0.0;

        if (Orientation == Orientation.Vertical)
        {
            var valueDelta = (vertical / available) * range;
            return IsDirectionReversed ? valueDelta : -valueDelta;
        }
        else
        {
            var valueDelta = (horizontal / available) * range;
            return IsDirectionReversed ? -valueDelta : valueDelta;
        }
    }
}
