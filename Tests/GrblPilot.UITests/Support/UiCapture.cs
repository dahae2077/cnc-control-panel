/*
 * UiCapture.cs - part of GrblPilot UI tests
 *
 * The harness's picture taking: the window, or one control, saved as the PNG an artifact bundle carries
 * and a person (or a vision model) reads.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Renders the window under test to a PNG. Used by the failure bundle and by the scenarios that leave a
/// picture of the moment a requirement is decided at.
/// </summary>
/// <remarks>
/// Nothing here drives the UI: the caller pumps the dispatcher before the frame is taken (the
/// <c>pump</c> parameter), because a frame taken with work still queued shows the state before the
/// change rather than after it.
/// </remarks>
internal static class UiCapture
{
    /// <summary>Saves the window's pixels as a PNG artifact (the <c>screen.png</c> of the bundle).</summary>
    /// <param name="window">The window under test.</param>
    /// <param name="pump">Flushes the dispatcher before the frame is taken.</param>
    /// <param name="path">Where the PNG goes; its directory is created.</param>
    /// <remarks>
    /// The bitmap is sized to the <b>content</b> but the <b>window</b> is what gets rendered:
    /// <c>Window.ActualHeight</c> includes the frame and title bar, which <c>RenderTargetBitmap</c> does
    /// not draw, so the frame's height came out as an untouched band along the bottom (measured: 38
    /// transparent rows, which a viewer shows as white and reads as an empty strip). Rendering the
    /// content instead is no better — the root panel has no background of its own, so the menu strip
    /// vanished. Popups (an open submenu, a drop-down) cannot appear in any
    /// <c>RenderTargetBitmap</c> of the window: they live in their own <c>HwndSource</c>.
    /// </remarks>
    public static void Window(Window window, Action pump, string path)
    {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(pump);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        pump();

        FrameworkElement content = window.Content as FrameworkElement ?? window;

        int width = (int)Math.Ceiling(content.ActualWidth);
        int height = (int)Math.Ceiling(content.ActualHeight);
        if (width <= 0 || height <= 0)
            throw new InvalidOperationException($"The window has no size ({width}x{height}); it was not shown.");

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window);

        Save(bitmap, path);
    }

    /// <summary>
    /// Saves one control's pixels. Used when a claim is about a *part* of the window — the colours of
    /// the program listing, say — so the picture that is looked at is the control itself instead of a
    /// crop of the whole frame (which means guessing where the control sits).
    /// </summary>
    /// <param name="element">The control to capture; it must be laid out and visible.</param>
    /// <param name="automationId">Its id, for the message a zero size raises.</param>
    /// <param name="pump">Flushes the dispatcher before the frame is taken.</param>
    /// <param name="path">Where the PNG goes; its directory is created.</param>
    /// <remarks>
    /// A control with a transparent background comes out transparent, and a viewer shows that as white
    /// (measured on the program listing). Read the colours, not the background, in such a PNG.
    /// <para>
    /// The pixels are cut out of a render of the <b>root</b> the control hangs from — its window, or a
    /// popup's own root — rather than out of a render aimed at the control. Two things are wrong with
    /// aiming at the control. Its content is drawn in the control's <b>parent</b> coordinates, so it
    /// comes back shifted and a bitmap of its own size is empty (the THC panel, 311x133 at (200,180),
    /// <c>iss-0031</c>); the brush-over-the-offset trick below answers that. And even with the offset
    /// taken out, a control's own controls can be left behind: the lathe talk panel (398x323) came out
    /// with its echo box, its talk and its help line but with the input row — a field and two keys —
    /// as a transparent band whose only painted pixels were the 155 of the button's label, while the
    /// same panel inside a window render had all of it (measured 2026-11-14). Cutting the control out
    /// of the root render has every one of them, and it was already the most complete of the four
    /// methods measured on the THC panel (31200 opaque pixels of 31200, against 31196 for the brush
    /// over the offset). The control has to be inside the root; one scrolled or clipped out of view is
    /// refused rather than captured as its own empty rectangle.
    /// </para>
    /// <para>
    /// A control with no presentation source yet (laid out, not on screen) falls back to the brush: it
    /// is the only one of the two that can draw what no window is showing.
    /// </para>
    /// </remarks>
    public static void Element(FrameworkElement element, string automationId, Action pump, string path)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(pump);
        ArgumentException.ThrowIfNullOrWhiteSpace(automationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        pump();

        int width = (int)Math.Ceiling(element.ActualWidth);
        int height = (int)Math.Ceiling(element.ActualHeight);

        if (width <= 0 || height <= 0)
            throw new InvalidOperationException(
                $"'{automationId}' has no size ({width}x{height}); it is not laid out, or not visible " +
                "(a collapsed control is 0x0 — show it before capturing it)");

        if (PresentationSource.FromVisual(element)?.RootVisual is FrameworkElement root)
        {
            Save(Cut(root, element, width, height, automationId), path);
            return;
        }

        Save(Render(element, width, height), path);
    }

    /// <summary>The control's own rectangle, cut out of one render of the root it hangs from.</summary>
    private static BitmapSource Cut(FrameworkElement root, FrameworkElement element,
                                    int width, int height, string automationId)
    {
        int rootWidth = Math.Max(1, (int)Math.Ceiling(root.ActualWidth));
        int rootHeight = Math.Max(1, (int)Math.Ceiling(root.ActualHeight));

        var bitmap = new RenderTargetBitmap(rootWidth, rootHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);

        Point at = ReferenceEquals(root, element)
            ? new Point(0, 0)
            : element.TransformToAncestor(root).Transform(new Point(0, 0));

        int x = (int)Math.Round(at.X);
        int y = (int)Math.Round(at.Y);

        if (x < 0 || y < 0 || x + width > rootWidth || y + height > rootHeight)
            throw new InvalidOperationException(
                $"'{automationId}' is not inside the {root.GetType().Name} it hangs from " +
                $"({x},{y} {width}x{height} in {rootWidth}x{rootHeight}): it is scrolled or clipped out " +
                "of view, so the picture would be a piece of something else");

        return new CroppedBitmap(bitmap, new Int32Rect(x, y, width, height));
    }

    /// <summary>
    /// The control alone, through a <see cref="VisualBrush"/> whose viewbox is its place in its parent —
    /// what to take when the control is not in a window yet.
    /// </summary>
    private static RenderTargetBitmap Render(FrameworkElement element, int width, int height)
    {
        // Both RenderTargetBitmap.Render and the brush work in the element's parent coordinates, so the
        // viewbox has to be moved by exactly the element's offset.
        Vector offset = VisualTreeHelper.GetOffset(element);

        var drawing = new DrawingVisual();
        using (DrawingContext dc = drawing.RenderOpen())
        {
            dc.DrawRectangle(new VisualBrush(element)
            {
                ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(offset.X, offset.Y, width, height),
                Stretch = Stretch.Fill,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
            }, null, new Rect(0, 0, width, height));
        }

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);

        return bitmap;
    }

    /// <summary>Encode the frame as a PNG where the bundle expects it.</summary>
    private static void Save(BitmapSource bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }
}
