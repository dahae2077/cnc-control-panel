using System.Runtime.InteropServices;

namespace GrblPilot.UITests.Support;

/// <summary>
/// The three Win32 probes that prove the harness does not disturb the desktop: who owns the
/// foreground window, and whether this thread holds keyboard focus. No input is ever injected, so
/// these must stay untouched for the whole run (docs/wpf-migration-design.md §6.4).
/// </summary>
internal static partial class Native
{
    [LibraryImport("user32.dll")]
    internal static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    internal static partial IntPtr GetFocus();
}
