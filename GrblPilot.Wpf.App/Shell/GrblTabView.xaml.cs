/*
 * GrblTabView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Shell;

/// <summary>
/// The main CNC interface: work-coordinate readout and signals on the left, the control panels, jog and
/// MDI on the right, the machine control bar along the bottom, and the program / console sub-tabs in
/// the middle. Every panel binds the ViewModel the shell owns, so the code-behind stays
/// <c>InitializeComponent()</c>.
/// </summary>
public partial class GrblTabView : UserControl
{
    public GrblTabView() => InitializeComponent();
}
