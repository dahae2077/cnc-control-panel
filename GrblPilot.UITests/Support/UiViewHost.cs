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
        ArgumentNullException.ThrowIfNull(view);

        view.DataContext = viewModel;

        OnInactiveWindow(session, view, assert, 480d, 360d);
    }

    /// <summary>
    /// Shows arbitrary content on an inactive window — for a claim about <b>what a control paints
    /// around itself</b>, which needs a surface whose pixels can be read next to it.
    /// </summary>
    /// <remarks>
    /// The caller owns <paramref name="content"/>: it is expected to carry a known background, so a
    /// pixel that is not that background was drawn by the control under test. The window is the caller's
    /// size, because a claim about what is painted <em>around</em> a control needs room around it.
    /// </remarks>
    public static void OnInactiveWindow(UiSession session, FrameworkElement content, Action<Ui> assert,
                                        double width, double height)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(assert);

        var window = new Window
        {
            Content = content,
            Width = width,
            Height = height,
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
