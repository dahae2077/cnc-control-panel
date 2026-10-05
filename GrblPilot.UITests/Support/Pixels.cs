/*
 * Pixels.cs - part of GrblPilot UI tests
 *
 * Counts what a visual actually drew, for the assertions a picture can settle.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Renders a visual to a bitmap and counts the pixels that differ from a background colour.
/// </summary>
/// <remarks>
/// This answers one question only: <b>was something drawn</b>. Whether what was drawn looks right is a
/// job for the vision model on the saved PNG — pixel statistics cannot see a broken layout
/// (docs/wpf-migration-design.md §6.5, AGENTS.md "UI 디버깅").
/// </remarks>
public static class Pixels
{
    /// <summary>Pixels of <paramref name="visual"/> that are not <paramref name="background"/>.</summary>
    public static int CountNonBackground(FrameworkElement visual, Color background)
    {
        ArgumentNullException.ThrowIfNull(visual);

        int width = (int)Math.Ceiling(visual.ActualWidth);
        int height = (int)Math.Ceiling(visual.ActualHeight);

        if (width <= 0 || height <= 0)
            return 0;

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        int stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);

        int count = 0;

        // Pbgra32 is B, G, R, A.
        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            if (pixels[i + 3] <= 8)
                continue;

            if (Math.Abs(pixels[i] - background.B) > 8
                || Math.Abs(pixels[i + 1] - background.G) > 8
                || Math.Abs(pixels[i + 2] - background.R) > 8)
                count++;
        }

        return count;
    }
}
