/*
 * THCMonitorView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.MachineStatus;

/// <summary>
/// Torch height control monitor. The host passes the <c>THCMonitorViewModel</c> as DataContext.
/// </summary>
public partial class THCMonitorView : UserControl
{
    public THCMonitorView() => InitializeComponent();
}
