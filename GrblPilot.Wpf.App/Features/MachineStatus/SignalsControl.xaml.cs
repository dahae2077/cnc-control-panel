/*
 * SignalsControl.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.MachineStatus;

/// <summary>
/// Limit switches, control signals and the check-mode toggle. The host passes the
/// <c>StatusViewModel</c> as DataContext.
/// </summary>
public partial class SignalsControl : UserControl
{
    public SignalsControl() => InitializeComponent();
}
