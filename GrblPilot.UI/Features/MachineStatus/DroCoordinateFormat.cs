/*
 * DroCoordinateFormat.cs - part of ioSender UI library
 *
 * How a DRO coordinate is written: decimal places, padding, and no negative zero.
 *
 * v0.01 / 2027-01-01 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.UI.Features.MachineStatus;

/// <summary>Pure text formatting of the DRO coordinates, shared by every DRO view.</summary>
public static class DroCoordinateFormat
{
    /// <summary>What the controller reports in millimetres.</summary>
    public const int DefaultDecimalPlaces = 3;

    /// <summary>What the controller reports in inches — it never sends more.</summary>
    public const int MaxDecimalPlaces = 4;

    /// <summary>Zero written with 0 … <see cref="MaxDecimalPlaces"/> decimals, indexed by decimal places.</summary>
    public static IReadOnlyList<string> Samples { get; } =
        [.. Enumerable.Range(0, MaxDecimalPlaces + 1).Select(n => Format(0d, n, 0, CultureInfo.InvariantCulture))];

    /// <summary>Pulls a stored or bound value into the supported range.</summary>
    public static int ClampDecimalPlaces(int decimalPlaces) => Math.Clamp(decimalPlaces, 0, MaxDecimalPlaces);

    /// <summary>
    /// Writes <paramref name="value"/> with a fixed number of decimals, the integer part (sign included)
    /// space-padded to <paramref name="minIntegerWidth"/> so the digits never shift.
    /// </summary>
    public static string Format(double value, int decimalPlaces, int minIntegerWidth, CultureInfo culture)
    {
        int decimals = ClampDecimalPlaces(decimalPlaces);
        string format = "F" + decimals.ToString(CultureInfo.InvariantCulture);
        string text = value.ToString(format, culture);

        // A small negative value rounds to "-0.0", and the fewer decimals, the more often it would.
        if (value < 0d && text.All(c => c is < '1' or > '9'))
            text = 0d.ToString(format, culture);

        int fractionWidth = decimals == 0 ? 0 : decimals + culture.NumberFormat.NumberDecimalSeparator.Length;
        return text.PadLeft(minIntegerWidth + fractionWidth);
    }
}
