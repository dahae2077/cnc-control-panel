/*
 * IShellNavigation.cs - part of ioSender UI library
 *
 * The shell's screens, as a feature sees them: the one thing a wizard needs is a way to send the
 * operator to the screen that runs what it just loaded.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// Brings the shell's screens to the front, for a feature that hands the operator something to look at.
/// </summary>
/// <remarks>
/// A feature does not need to know the shell, only this: the lathe wizard loads a program into the job
/// and asks for the main screen — where the listing, the toolpath and the cycle-start control are. The
/// shell is what listens (<see cref="MainScreenRequested"/>) and selects its own tab, so a wizard stays
/// testable without a window and the shell keeps its tab index to itself.
/// </remarks>
public interface IShellNavigation
{
    /// <summary>Ask the shell to bring its main operating screen (the rail's main tab) to the front.</summary>
    void ShowMainScreen();

    /// <summary>
    /// Raised when a feature asked for the main screen; the shell answers by selecting its main tab.
    /// </summary>
    /// <remarks>
    /// Raised on the caller's thread — a command runs on the UI thread, which is where selecting a tab
    /// belongs. What "main screen" means is the shell's to decide; nothing here knows about tabs.
    /// </remarks>
    event EventHandler? MainScreenRequested;
}
