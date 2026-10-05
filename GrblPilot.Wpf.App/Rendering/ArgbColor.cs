/*
 * ArgbColor.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Media;

namespace GrblPilot.Wpf.App.Rendering;

/// <summary>
/// Turns the packed <c>0xAARRGGBB</c> values the viewer config carries into a WPF colour.
/// </summary>
/// <remarks>
/// Avalonia's <see cref="Color"/> has <c>FromUInt32</c>; WPF's does not (measured — CS0117), and the
/// config, the geometry buffers and the Core layer all speak the packed form, so one adapter keeps the
/// call sites readable.
/// </remarks>
internal static class ArgbColor
{
    /// <summary>The colour packed as <c>0xAARRGGBB</c>.</summary>
    public static Color FromUint32(uint argb) => Color.FromArgb(
        (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);
}
