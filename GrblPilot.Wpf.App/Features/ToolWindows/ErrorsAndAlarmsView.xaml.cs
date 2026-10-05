/*
 * ErrorsAndAlarmsView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;

namespace GrblPilot.Wpf.App.Features.ToolWindows;

/// <summary>
/// Grbl error / alarm code reference. The ViewModel owns the content; this file only loads the XAML.
/// </summary>
public partial class ErrorsAndAlarmsView : Window
{
    public ErrorsAndAlarmsView() => InitializeComponent();
}
