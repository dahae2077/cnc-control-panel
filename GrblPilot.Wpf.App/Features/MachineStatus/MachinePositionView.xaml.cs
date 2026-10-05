/*
 * MachinePositionView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.MachineStatus;

/// <summary>
/// Machine position flyout. The host passes the <c>MachinePositionViewModel</c> as DataContext.
/// </summary>
public partial class MachinePositionView : UserControl
{
    public MachinePositionView() => InitializeComponent();
}
