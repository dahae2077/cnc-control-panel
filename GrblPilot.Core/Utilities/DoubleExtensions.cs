/*
 * DoubleExtensions.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Utilities;

/// <summary>
/// Extension and utility methods for double values.
/// </summary>
public static class DoubleExtensions
{
    public static string ToInvariantString(this double value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    public static string ToInvariantString(this double value, string format)
    {
        return value.ToString(format, CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Assign value to holder if different, returning whether a change occurred.
    /// </summary>
    public static bool Assign(double value, ref double holder)
    {
        bool changed;

        if ((changed = double.IsNaN(value) ? !double.IsNaN(holder) : holder != value))
            holder = value;

        return changed;
    }

    /// <summary>
    /// Parse a comma-separated list of doubles.
    /// </summary>
    public static double[] ParseList(string s)
    {
        string[] v = s.Split(',');
        double[] values = new double[v.Length];

        for (int i = 0; i < v.Length; i++)
        {
            if (!double.TryParse(v[i], NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out values[i]))
                values[i] = 0.0d;
        }

        return values;
    }

    /// <summary>
    /// Parse a double from string, returning NaN on failure.
    /// </summary>
    public static double Parse(string value)
    {
        double result = double.NaN;

        if (value != null)
        {
            value = value.Trim();

            if (value.Length == 0 || !double.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out result))
                result = double.NaN;
        }

        return result;
    }
}
