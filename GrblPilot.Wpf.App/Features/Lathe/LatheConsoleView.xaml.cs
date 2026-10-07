/*
 * LatheConsoleView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Lathe;

/// <summary>
/// The lathe console's own page — the action palette, the figure and its settings, the sequence and the
/// Korean script with the GCode — placed in the middle of the lathe screen by
/// <see cref="LatheWizardView"/>. Everything it does lives in <c>LatheViewModel</c>.
/// </summary>
public partial class LatheConsoleView : UserControl
{
    public LatheConsoleView() => InitializeComponent();
}
