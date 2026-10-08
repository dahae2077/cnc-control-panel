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
    /// <remarks>
    /// Rendered on its own: the element's offset from its parent is carried into the bitmap, and the
    /// pixels that fall outside it are lost (measured — a canvas centred in its window counted 0 this
    /// way). An element that does not sit at the window's origin is measured through
    /// <see cref="CountNonBackground(Window, Color, Rect?)"/> instead.
    /// </remarks>
    public static int CountNonBackground(FrameworkElement visual, Color background)
    {
        ArgumentNullException.ThrowIfNull(visual);

        int width = (int)Math.Ceiling(visual.ActualWidth);
        int height = (int)Math.Ceiling(visual.ActualHeight);

        if (width <= 0 || height <= 0)
            return 0;

        int stride = width * 4;
        byte[] pixels = Render(visual, width, height, stride);

        int count = 0;

        for (int i = 0; i + 3 < pixels.Length; i += 4)
        {
            if (!IsBackground(pixels, i, background))
                count++;
        }

        return count;
    }

    /// <summary>
    /// Pixels of a shown window that are not <paramref name="background"/>, inside
    /// <paramref name="region"/> — the whole window when it is left out.
    /// </summary>
    /// <remarks>
    /// Coordinates are the window content's, so an element inside it maps over with
    /// <c>TransformToAncestor</c>.
    /// </remarks>
    public static int CountNonBackground(Window window, Color background, Rect? region = null) =>
        Count(window, background,
            (x, y) => region is not Rect rect
                      || (x >= rect.Left && x < rect.Right && y >= rect.Top && y < rect.Bottom));

    /// <summary>
    /// Pixels of a shown window that are not <paramref name="background"/> and lie <b>outside</b>
    /// <paramref name="inside"/> — what a control painted beyond the area it was given.
    /// </summary>
    /// <remarks>
    /// WPF does not clip an element to its layout bounds: an element that draws outside itself paints
    /// over whatever is next to it unless it asks for the clip (measured — a bare
    /// <c>FrameworkElement</c> painting past its bounds leaked 51,600 pixels, and
    /// <c>ClipToBounds = true</c> took that to 0). So this is how "the drawing stays in its own panel"
    /// is pinned.
    /// </remarks>
    public static int CountNonBackgroundOutside(Window window, Color background, Rect inside) =>
        Count(window, background,
            (x, y) => x < inside.Left || x >= inside.Right || y < inside.Top || y >= inside.Bottom);

    /// <summary>Counts the pixels of the window's content that pass <paramref name="include"/>.</summary>
    private static int Count(Window window, Color background, Func<int, int, bool> include)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (window.Content is not FrameworkElement content)
            throw new InvalidOperationException("The window has no content to measure.");

        int width = (int)Math.Ceiling(content.ActualWidth);
        int height = (int)Math.Ceiling(content.ActualHeight);

        if (width <= 0 || height <= 0)
            throw new InvalidOperationException($"The window has no size ({width}x{height}); it was not shown.");

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);

        int stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);

        int count = 0;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (include(x, y) && !IsBackground(pixels, ((y * width) + x) * 4, background))
                    count++;
            }
        }

        return count;
    }

    /// <summary>A pixel nothing painted, or one that matches the background colour.</summary>
    private static bool IsBackground(byte[] pixels, int index, Color background)
    {
        if (pixels[index + 3] <= 8)
            return true;

        // Pbgra32 is B, G, R, A.
        return Math.Abs(pixels[index] - background.B) <= 8
               && Math.Abs(pixels[index + 1] - background.G) <= 8
               && Math.Abs(pixels[index + 2] - background.R) <= 8;
    }

    private static byte[] Render(FrameworkElement visual, int width, int height, int stride)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);

        return pixels;
    }
}
