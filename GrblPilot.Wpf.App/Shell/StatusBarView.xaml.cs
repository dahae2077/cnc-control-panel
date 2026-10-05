/*
 * StatusBarView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Shell;

/// <summary>
/// The window's status bar. It binds the shell's own <c>MainViewModel</c> (state, buffers, WCS, jog
/// step), so it inherits the window's DataContext and needs no code of its own.
/// </summary>
public partial class StatusBarView : UserControl
{
    public StatusBarView() => InitializeComponent();
}
