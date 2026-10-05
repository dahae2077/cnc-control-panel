/*
 * UiViewHost.cs - part of GrblPilot UI tests
 *
 * Puts a single view on an inactive window so it can be inspected on its own.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;

namespace GrblPilot.UITests.Support;

/// <summary>
/// Hosts one view on a window of its own. Panels whose host arrives in a later phase are verified
/// this way, so a broken converter, a mistyped automation id or a binding that renders nothing cannot
/// sit unnoticed until the shell shows them (docs/wpf-migration-design.md §6.3).
/// </summary>
/// <remarks>
/// The window is shown — a window that is never shown renders nothing at all — but never activated and
/// never in the taskbar, so it cannot take the user's focus (design §6.4).
/// </remarks>
public static class UiViewHost
{
    /// <summary>Shows <paramref name="view"/> with <paramref name="viewModel"/>, runs the assertions, closes it.</summary>
    public static void OnInactiveWindow(UiSession session, UserControl view, object viewModel,
                                        Action<Ui> assert)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(assert);

        view.DataContext = viewModel;

        var window = new Window
        {
            Content = view,
            Width = 480,
            Height = 360,
            ShowActivated = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };

        try
        {
            window.Show();
            session.Ui.Pump();
            assert(new Ui(window));
        }
        finally
        {
            window.Close();
            session.Ui.Pump();
        }
    }
}
