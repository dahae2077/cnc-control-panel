/*
 * MachineSidePanelsView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Shell;

/// <summary>
/// The machine's columns, right of a screen's content: the DRO, the coolant/spindle/override widgets,
/// the jog and the MDI, and the probing/THC/macro column beside them.
/// </summary>
/// <remarks>
/// Shared by the main screen and the lathe console, both bound to the shell's own ViewModel — every
/// panel takes its own ViewModel as DataContext, so this view only places them.
/// </remarks>
public partial class MachineSidePanelsView : UserControl
{
    public MachineSidePanelsView() => InitializeComponent();
}
