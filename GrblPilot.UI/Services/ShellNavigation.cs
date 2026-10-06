/*
 * ShellNavigation.cs - part of ioSender UI library
 *
 * The bookkeeping behind IShellNavigation: a feature raises the request, the shell hears it.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

namespace GrblPilot.UI.Services;

/// <summary>
/// The plain implementation of <see cref="IShellNavigation"/>: a request in, an event out.
/// </summary>
/// <remarks>
/// It holds nothing and decides nothing — the shell is the only listener, and it is the shell that
/// turns the request into "select the main tab". That keeps the wizard and the shell from needing to
/// know each other, which is what lets the wizard run in a test with no window at all.
/// </remarks>
public sealed class ShellNavigation : IShellNavigation
{
    /// <inheritdoc />
    public event EventHandler? MainScreenRequested;

    /// <inheritdoc />
    public void ShowMainScreen() => MainScreenRequested?.Invoke(this, EventArgs.Empty);
}
