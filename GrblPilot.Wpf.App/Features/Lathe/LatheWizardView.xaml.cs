/*
 * LatheWizardView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Lathe;

/// <summary>
/// The lathe screen — the console in the middle, with the machine's own columns and the run bar beside
/// it, exactly as the main screen has them. Everything on it lives in <c>LatheViewModel</c>.
/// </summary>
public partial class LatheWizardView : UserControl
{
    public LatheWizardView() => InitializeComponent();
}
