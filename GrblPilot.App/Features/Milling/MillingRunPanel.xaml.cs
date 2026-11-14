/*
 * MillingRunPanel.xaml.cs - part of ioSender App (WPF)
 *
 * The milling page's right column: the safety gate, the air run, and the program it hands over.
 */

using System.Windows.Controls;

namespace GrblPilot.App.Features.Milling;

/// <summary>The run column of the milling page — what stands between the job and the cut.</summary>
public partial class MillingRunPanel : UserControl
{
    public MillingRunPanel() => InitializeComponent();
}
