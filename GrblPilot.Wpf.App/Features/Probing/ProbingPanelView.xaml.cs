/*
 * ProbingPanelView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Probing;

/// <summary>
/// Probing widget: the probe-direction pad and the probe move's feed and distance. The chosen
/// direction is the ViewModel's
/// (<see cref="GrblPilot.UI.Features.Probing.ProbingViewModel"/>), so the shell has it to act on.
/// </summary>
public partial class ProbingPanelView : UserControl
{
    public ProbingPanelView() => InitializeComponent();
}
