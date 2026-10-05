/*
 * ExecutedLineToForegroundConverter.cs - part of ioSender App (WPF)
 *
 * Colours a program listing row by where the run has got to: the part behind the controller is dimmed,
 * the line it is on is green.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace GrblPilot.Wpf.App.Converters;

/// <summary>
/// Line number + executed line + whether the job is running → the row's text colour.
/// </summary>
/// <remarks>
/// <para>
/// A list of three rows in, one value out, so the listing does not need a flag per line: a 50,000-line
/// program would otherwise raise a change notification for every line as the run advances, and every
/// one of them would land on the grid.
/// </para>
/// <para>
/// The colours are chosen to sit beside the system's selection highlight rather than to replace it: a
/// selected row keeps its blue background and only its text colour says "already cut" or "cutting now".
/// </para>
/// </remarks>
public sealed class ExecutedLineToForegroundConverter : IMultiValueConverter
{
    /// <summary>Behind the controller: dimmed, but readable.</summary>
    private static readonly SolidColorBrush ExecutedBrush = Frozen(Color.FromRgb(0x9E, 0x9E, 0x9E));

    /// <summary>The line the controller is working on.</summary>
    private static readonly SolidColorBrush CurrentBrush = Frozen(Color.FromRgb(0x4C, 0xAF, 0x50));

    /// <summary>
    /// A line that has not been reached yet: the head's own light text colour. Returned explicitly
    /// rather than left to inheritance, because the row style is the only thing that sets this property
    /// — falling back hands the colour to whatever the grid's theme says, and that is how the
    /// not-yet-executed lines ended up black on a grey listing (reported by the operator).
    /// </summary>
    private static readonly SolidColorBrush PendingBrush = Frozen(Color.FromRgb(0xE0, 0xE0, 0xE0));

    /// <inheritdoc />
    public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Length < 3
            || values[0] is not uint lineNumber
            || values[1] is not int executedLine
            || values[2] is not bool running)
        {
            return PendingBrush;
        }

        if (executedLine <= 0)
            return PendingBrush;

        if (lineNumber == (uint)executedLine && running)
            return CurrentBrush;

        return lineNumber < (uint)executedLine ? ExecutedBrush : PendingBrush;
    }

    /// <inheritdoc />
    public object[] ConvertBack(object value, Type[] targetTypes, object? parameter, CultureInfo culture)
        => throw new NotSupportedException("The listing's colour is one way only.");

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
