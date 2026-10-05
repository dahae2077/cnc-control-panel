/*
 * ToolView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Tools;

/// <summary>
/// Tool table: number, description, length/diameter offsets and the tool type per row.
/// </summary>
public partial class ToolView : UserControl
{
    public ToolView() => InitializeComponent();
}
