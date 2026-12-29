/*
 * DebugWindowView.xaml.cs - part of GrblPilot App (WPF)
 */

using System.Windows.Controls;

namespace GrblPilot.App.Features.ToolWindows;

/// <summary>
/// Live diagnostics and error log viewer hosted inside the Help → Debug Window window.
/// </summary>
public partial class DebugWindowView : UserControl
{
    public DebugWindowView() => InitializeComponent();
}
