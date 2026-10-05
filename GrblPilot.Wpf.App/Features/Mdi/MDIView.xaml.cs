/*
 * MDIView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Mdi;

/// <summary>
/// Manual data input: the command box (with history and completion via the MdiInput behaviour) and the
/// cycle-start / feed-hold buttons.
/// </summary>
public partial class MDIView : UserControl
{
    public MDIView() => InitializeComponent();
}
