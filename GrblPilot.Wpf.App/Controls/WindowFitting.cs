/*
 * WindowFitting.cs - part of ioSender App (WPF)
 *
 * Keeps a window inside the work area of the monitor it opens on.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GrblPilot.Wpf.App.Controls;

/// <summary>
/// Caps a window to the work area of the screen it opens on (docs/wpf-migration-file-map.md R14).
/// </summary>
/// <remarks>
/// <para>
/// The main window asks for a Full HD desktop, which is the right default for a machine controller —
/// but a window is not clipped to the screen, so on a smaller work area it would open with its right
/// edge and its status bar somewhere off-screen, with no way to reach them. The requested size is
/// therefore capped to what the monitor offers, in the monitor's own scale.
/// </para>
/// <para>
/// WinForms is not referenced (it cannot be: its assemblies collide with the WPF ones), so the monitor
/// and DPI come from <c>user32</c> through <see cref="WindowInteropHelper"/>'s handle. The application
/// manifest declares PerMonitorV2, which is what makes <c>GetDpiForWindow</c> report the monitor's
/// scale rather than the system's.
/// </para>
/// </remarks>
public static class WindowFitting
{
    private const int MonitorDefaultToNearest = 2;

    /// <summary>Cap the window to the work area of the screen it opens on (default: off).</summary>
    public static readonly DependencyProperty FitToWorkAreaProperty =
        DependencyProperty.RegisterAttached(
            "FitToWorkArea", typeof(bool), typeof(WindowFitting),
            new PropertyMetadata(false, OnFitToWorkAreaChanged));

    /// <summary>Whether the window is capped to the work area.</summary>
    public static bool GetFitToWorkArea(DependencyObject element) =>
        (bool)element.GetValue(FitToWorkAreaProperty);

    /// <summary>Turns the work-area cap on or off.</summary>
    public static void SetFitToWorkArea(DependencyObject element, bool value) =>
        element.SetValue(FitToWorkAreaProperty, value);

    /// <summary>
    /// The size to open with: <paramref name="requested"/> capped by <paramref name="workArea"/>.
    /// A small screen shrinks the window; one with room to spare never enlarges it.
    /// </summary>
    public static Size Fitting(Size requested, Size workArea) =>
        new(Math.Min(requested.Width, workArea.Width), Math.Min(requested.Height, workArea.Height));

    /// <summary>
    /// The work area of the monitor the window is on, in device-independent units — the taskbar and
    /// other docked bars are excluded, so the status bar stays reachable.
    /// </summary>
    public static Size WorkAreaOf(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);

        nint hwnd = new WindowInteropHelper(window).Handle;

        if (hwnd == 0)
            return default;

        nint monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        var info = new MonitorInformation { Size = Marshal.SizeOf<MonitorInformation>() };

        if (monitor == 0 || !GetMonitorInfo(monitor, ref info))
            return default;

        double scale = GetDpiForWindow(hwnd) / 96.0;

        if (scale <= 0)
            scale = 1;

        return new Size(
            (info.Work.Right - info.Work.Left) / scale,
            (info.Work.Bottom - info.Work.Top) / scale);
    }

    /// <summary>Caps the window to its monitor's work area. A no-op when the window has no handle yet.</summary>
    public static void Apply(Window window)
    {
        Size workArea = WorkAreaOf(window);

        if (workArea.Width <= 0 || workArea.Height <= 0)
            return;

        Size fitting = Fitting(new Size(window.Width, window.Height), workArea);

        window.Width = fitting.Width;
        window.Height = fitting.Height;
    }

    private static void OnFitToWorkAreaChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Window window)
            return;

        // Re-added rather than duplicated when the property is set more than once.
        window.SourceInitialized -= OnSourceInitialized;

        if (e.NewValue is not true)
            return;

        if (new WindowInteropHelper(window).Handle != 0)
            Apply(window);
        else
            window.SourceInitialized += OnSourceInitialized;
    }

    /// <summary>The monitor is only known once the window exists, so the fitting happens on the way up.</summary>
    private static void OnSourceInitialized(object? sender, EventArgs e)
    {
        if (sender is Window window)
            Apply(window);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInformation
    {
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public int Flags;
    }

    [DllImport("user32.dll")]
    private static extern nint MonitorFromWindow(nint hwnd, int flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(nint monitor, ref MonitorInformation info);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);
}
