/*
 * ToolChangePromptView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Job;

/// <summary>
/// The manual tool change dialog's view, hosted in a modal window by <c>WindowService</c>.
/// </summary>
public partial class ToolChangePromptView : UserControl
{
    public ToolChangePromptView() => InitializeComponent();
}
