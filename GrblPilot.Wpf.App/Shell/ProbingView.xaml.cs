/*
 * ProbingView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Shell;

/// <summary>
/// Probing widget (GrblTabView's widget column). Shell-hosted, not a feature: the probing wizard has
/// no ViewModel yet, so the panel binds nothing and its buttons stay disabled.
/// </summary>
public partial class ProbingView : UserControl
{
    public ProbingView() => InitializeComponent();
}
