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
    /// The element is copied out through a <see cref="VisualBrush"/>, <b>not</b> rendered directly:
    /// both <c>RenderTargetBitmap.Render(visual)</c> and the brush work in the visual's <b>parent</b>
    /// coordinates, so an element that sits away from its parent's origin is shifted by that offset and
    /// a bitmap of its own size comes back empty. Measured on the THC panel of the shell (311x133,
    /// <c>iss-0031</c>): the direct render left a 290-byte single-colour PNG that a person could not
    /// judge, which is worse than no picture at all — it reads as "the panel is blank". Putting the
    /// brush's viewbox on the element's rectangle <b>including</b> its offset, and filling the bitmap
    /// with it, takes the offset out. Measured side by side on a 200x130 control at (200,180) — opaque
    /// pixels out of 31200: direct render 0 · viewbox at the origin 0 · viewbox at the offset 31196 ·
    /// cropping a render of the whole window 31200.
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

        // Where the element sits in its parent; the render has to be moved back by exactly this much.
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

        Save(bitmap, path);
    }

    /// <summary>Encode the frame as a PNG where the bundle expects it.</summary>
    private static void Save(RenderTargetBitmap bitmap, string path)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
    }
}
