/*
 * ToolpathView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Viewer;

/// <summary>
/// The 3D toolpath pane: the camera toolbar over the canvas that draws the path.
/// </summary>
public partial class ToolpathView : UserControl
{
    public ToolpathView() => InitializeComponent();
}
