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

namespace GrblPilot.Wpf.App.Converters;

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
/// Converter={StaticResource BoolToVisibility}}"</c> (docs/wpf-migration-design.md §4.1, rule R5).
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
/// The same, inverted — for Avalonia's <c>IsVisible="{Binding !X}"</c> (rule R12). WPF cannot chain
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
/// <c>TextBox.Watermark</c>, which does not exist here (rule R21). The hint is a TextBlock layered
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
/// A boolean that decides whether an element keeps its place: <c>false</c> is
/// <see cref="Visibility.Hidden"/>, never <c>Collapsed</c>, so an element that disappears leaves its
/// space behind instead of shifting everything around it.
/// </summary>
/// <remarks>
/// The jog panel's A/B/C pairs use it. Those buttons are laid out for axes the controller may not
/// have, and hiding the ones it does not have must not move the Cancel button or resize the panel.
/// </remarks>
public sealed class BoolToHiddenVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool flag && flag ? Visibility.Visible : Visibility.Hidden;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Visibility visibility && visibility == Visibility.Visible;
}
