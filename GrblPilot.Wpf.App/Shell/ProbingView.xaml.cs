/*
 * ProbingView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Shell;

/// <summary>
/// Probing tab. Shell-hosted (not a feature) because the probing wizard has no ViewModel yet.
/// </summary>
public partial class ProbingView : UserControl
{
    public ProbingView() => InitializeComponent();
}
