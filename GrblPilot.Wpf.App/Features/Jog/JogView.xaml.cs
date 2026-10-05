/*
 * JogView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Jog;

/// <summary>
/// The jog panel: step and feed selection, the per-axis press/release buttons, and keyboard jogging
/// while the panel holds focus (the JogPanelInput behaviour).
/// </summary>
public partial class JogView : UserControl
{
    public JogView() => InitializeComponent();
}
