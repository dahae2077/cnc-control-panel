/*
 * WpfHost.cs - part of GrblPilot UI tests
 *
 * The harness's one place that puts a window on screen: parked outside the virtual screen, never
 * activated, never in the taskbar.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using System.Windows;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Shows a harness window without disturbing the desktop. Every test window goes through
/// <see cref="ShowOffscreen"/> — the UI contract audit counts a direct <c>Show()</c> in a test file
/// as a violation.
/// </summary>
/// <remarks>
/// The window must be shown: one that never is renders nothing and reports zero sizes. It has no
/// business being where the operator can see it, though, so it is parked beyond the virtual screen
/// instead of on it. All the harness's pictures come from <c>RenderTargetBitmap</c>, which reads the
/// visual tree rather than the desktop, so the captured frames are the same either way.
/// </remarks>
public static class WpfHost
{
    /// <summary>Parks <paramref name="window"/> outside the virtual screen and shows it.</summary>
    /// <param name="window">The window to show; it is not activated and not put in the taskbar.</param>
    /// <param name="width">Window width, or null to keep the width the window already has.</param>
    /// <param name="height">Window height, or null to keep the height the window already has.</param>
    public static void ShowOffscreen(Window window, double? width = null, double? height = null)
    {
        ArgumentNullException.ThrowIfNull(window);

        ParkOffscreen(window, width, height);
        window.Show();
    }

    /// <summary>
    /// Sets the state and place a window needs before it is shown: normal state, no activation, no
    /// taskbar entry, and a position clear of every monitor.
    /// </summary>
    /// <remarks>
    /// The place is measured from the virtual screen (not a fixed <c>-10000</c>) so a monitor arranged
    /// to the left of or above the primary one is still cleared, and the state is reset because a
    /// window restored from saved placement may come back maximized — a maximized window ignores
    /// <c>Left</c>/<c>Top</c> and covers a monitor. A size is set only when one is given, so a window
    /// that sizes itself keeps that size.
    /// </remarks>
    public static void ParkOffscreen(Window window, double? width = null, double? height = null)
    {
        ArgumentNullException.ThrowIfNull(window);

        double w = width ?? (double.IsFinite(window.Width) && window.Width > 0 ? window.Width : 1600);
        double h = height ?? (double.IsFinite(window.Height) && window.Height > 0 ? window.Height : 1000);

        window.WindowState = WindowState.Normal;
        window.Topmost = false;
        window.ShowActivated = false;
        window.ShowInTaskbar = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;

        if (width is > 0)
            window.Width = width.Value;

        if (height is > 0)
            window.Height = height.Value;

        window.Left = SystemParameters.VirtualScreenLeft - w;
        window.Top = SystemParameters.VirtualScreenTop - h;
    }
}
