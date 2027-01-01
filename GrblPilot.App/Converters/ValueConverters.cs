/*
 * ValueConverters.cs - part of ioSender App (WPF)
 *
 * Value converters shared by the WPF views.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace GrblPilot.App.Converters;

/// <summary>
/// Inverts a boolean value.  true → false, false → true (null/unsupported → false).
/// </summary>
public sealed class InvertBoolConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool flag && !flag;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool flag && !flag;
}

/// <summary>
/// Converts a boolean to an indicator brush: true → green, false → gray.
/// Used for limit switches, control signals and the THC monitor LEDs.
/// One-way only; writing a brush back into a signal flag is meaningless.
/// </summary>
public sealed class BoolToLedConverter : IValueConverter
{
    private static readonly SolidColorBrush OnBrush = new(Colors.LimeGreen);
    private static readonly SolidColorBrush OffBrush = new(Colors.Gray);

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool flag && flag ? OnBrush : OffBrush;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;
}

/// <summary>
/// Booleans are a visibility here, not a flag: Avalonia's <c>IsVisible</c> (bool) has no counterpart
/// in WPF, whose <see cref="Visibility"/> is a three-value enum. Every <c>IsVisible="{Binding …}"</c>
/// in the Avalonia views becomes <c>Visibility="{Binding …,
/// Converter={StaticResource BoolToVisibility}}"</c>.
/// </summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool flag && flag ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Visibility visibility && visibility == Visibility.Visible;
}

/// <summary>
/// The same, inverted — for Avalonia's <c>IsVisible="{Binding !X}"</c>. WPF cannot chain
/// converters inside one binding, so a negated bool needs its own converter.
/// </summary>
public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool flag && flag ? Visibility.Collapsed : Visibility.Visible;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Visibility visibility && visibility != Visibility.Visible;
}

/// <summary>
/// Shows something while a bound string is empty — the WPF replacement for Avalonia's
/// <c>TextBox.Watermark</c>, which does not exist here. The hint is a TextBlock layered
/// over the box with <c>IsHitTestVisible="False"</c> so clicks still reach the text box.
/// </summary>
public sealed class EmptyStringToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => string.IsNullOrEmpty(value as string) ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;
}

/// <summary>
/// Shares the jog step row between the selector and the box for a typed step: while a preset step is
/// chosen the selector takes the whole row, and once the operator types their own step it drops back
/// to its usual width so the box beside it has something to type into.
/// </summary>
/// <remarks>
/// This returns a <see cref="GridLength"/> — a track width — rather than a width for the control, so
/// the split lives in the row's column definitions and the selector stays a plain <c>ComboBox</c>
/// with no style of its own. <c>ConverterParameter</c> names the track: <c>"selector"</c> for the
/// selector's, anything else for the typed-entry one.
/// </remarks>
public sealed class StepSelectorTrackConverter : IValueConverter
{
    /// <summary>
    /// Width of the selector's track once the typed box appears beside it. A little wider than the
    /// selector itself, because the selector carries a margin on that side.
    /// </summary>
    private const double SelectorWidth = 90d;

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool typed = value is bool flag && flag;

        if ((parameter as string) != "typed")
            return typed ? new GridLength(SelectorWidth) : new GridLength(1d, GridUnitType.Star);

        return typed ? new GridLength(1d, GridUnitType.Star) : new GridLength(0d);
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;
}

/// <summary>
/// Parses an invariant-culture point list string (e.g. <c>"0,10 50,0 100,10"</c>) into a frozen
/// WPF <see cref="PointCollection"/> so graph ViewModels stay UI-framework independent.
/// </summary>
public sealed class StringToPointCollectionConverter : IValueConverter
{
    private static readonly PointCollection Empty = new();

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string text || string.IsNullOrWhiteSpace(text))
            return Empty;

        try
        {
            PointCollection parsed = PointCollection.Parse(text);
            parsed.Freeze();
            return parsed;
        }
        catch (FormatException)
        {
            return Empty;
        }
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;
}

/// <summary>
/// Formats a DRO coordinate with 3 fixed decimal places and a space-padded integer part so
/// monospaced digits and decimal points never shift.
/// <list type="bullet">
/// <item><description>Default (linear axes): sign plus 4 integer digits (5 chars, e.g. <c>"-1234.567"</c>).</description></item>
/// <item><description><c>ConverterParameter="rotary"</c>: sign plus 3 integer digits (4 chars, e.g. <c>"-360.000"</c>).</description></item>
/// <item><description><c>ConverterParameter="°"</c>: sign plus 3 integer digits with a trailing <c>°</c> suffix.</description></item>
/// </list>
/// </summary>
public sealed class DroCoordinateConverter : IValueConverter
{
    private const int LinearMinIntegerWidth = 5;
    private const int RotaryMinIntegerWidth = 4;

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double number = value switch
        {
            double d => d,
            float f => f,
            decimal m => (double)m,
            int i => i,
            long l => l,
            _ => 0d
        };

        string param = parameter as string ?? string.Empty;
        bool isRotary = param is "rotary" or "°";
        int minIntegerWidth = isRotary ? RotaryMinIntegerWidth : LinearMinIntegerWidth;

        string formatted = number.ToString("F3", culture);
        string decimalSeparator = culture.NumberFormat.NumberDecimalSeparator;
        int separatorIndex = formatted.IndexOf(decimalSeparator, StringComparison.Ordinal);
        int integerLength = separatorIndex >= 0 ? separatorIndex : formatted.Length;

        if (integerLength < minIntegerWidth)
            formatted = formatted.PadLeft(formatted.Length + (minIntegerWidth - integerLength), ' ');

        return param == "°" ? formatted + "°" : formatted;
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;
}

/// <summary>
/// Scales a font size proportionally to a container's <c>ActualHeight</c>, clamped to a readable range.
/// Optional <c>ConverterParameter</c>: <c>"ratio,min,max"</c> in invariant culture (defaults to <c>0.48,16.5,72</c>).
/// </summary>
public sealed class HeightToFontSizeConverter : IValueConverter
{
    private const double DefaultRatio = 0.48;
    private const double DefaultMin = 16.5;
    private const double DefaultMax = 72.0;

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        double ratio = DefaultRatio;
        double min = DefaultMin;
        double max = DefaultMax;

        if (parameter is string spec && !string.IsNullOrWhiteSpace(spec))
        {
            string[] parts = spec.Split(',');
            if (parts.Length >= 1 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double r))
                ratio = r;
            if (parts.Length >= 2 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double lo))
                min = lo;
            if (parts.Length >= 3 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double hi))
                max = hi;
        }

        if (value is not double height || double.IsNaN(height) || double.IsInfinity(height) || height <= 0)
            return min;

        return Math.Clamp(height * ratio, min, max);
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;
}


/// <summary>
/// Converts a container's <c>ActualWidth</c> into a right <see cref="Thickness"/> equal to a fraction
/// of that width (e.g. parameter <c>"0.1"</c> for 1/10 of a 10-character monospace DRO readout).
/// </summary>
public sealed class RightMarginFractionConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not double width || double.IsNaN(width) || double.IsInfinity(width) || width <= 0)
            return new Thickness(0);

        double fraction = 0.0;
        if (parameter is string spec)
            double.TryParse(spec, NumberStyles.Float, CultureInfo.InvariantCulture, out fraction);

        return new Thickness(0, 0, Math.Max(0, width * fraction), 0);
    }

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => DependencyProperty.UnsetValue;
}
