/*
 * Contrast.cs - part of GrblPilot UI tests
 *
 * Contrast ratio between two colours (WCAG 2.x relative luminance). Readability is a claim a test can
 * settle with arithmetic: the operator's report was "black code on a grey listing", which is a ratio.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Media;

namespace GrblPilot.UITests.Support;

/// <summary>Readability maths for colour assertions.</summary>
public static class Contrast
{
    /// <summary>
    /// The ratio between two colours, from 1 (identical) to 21 (black against white). The usual
    /// thresholds are 4.5 for body text and 3 for large or deliberately dimmed text.
    /// </summary>
    public static double Ratio(Color first, Color second)
    {
        double a = Luminance(first);
        double b = Luminance(second);

        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>Relative luminance of a colour, per WCAG.</summary>
    public static double Luminance(Color color)
    {
        static double Channel(byte value)
        {
            double v = value / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }
}
