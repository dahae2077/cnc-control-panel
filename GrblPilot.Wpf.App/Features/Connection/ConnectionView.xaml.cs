/*
 * ConnectionView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Connection;

/// <summary>
/// Communication connection bar — COM port, baud rate, connect/disconnect.
/// </summary>
public partial class ConnectionView : UserControl
{
    public ConnectionView() => InitializeComponent();
}
