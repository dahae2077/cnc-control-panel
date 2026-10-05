/*
 * OverrideView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.MachineStatus;

/// <summary>
/// Override widget: the live feed rate and the feed, rapid and spindle override dials. The host
/// passes the <c>OverrideViewModel</c> as DataContext.
/// </summary>
public partial class OverrideView : UserControl
{
    public OverrideView() => InitializeComponent();
}
