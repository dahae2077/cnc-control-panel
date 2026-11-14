/*
 * MillingCutPanel.xaml.cs - part of ioSender App (WPF)
 *
 * The milling page's drawing card: the block with its size boxes on it, the cut settings beside it, and
 * the levels underneath. The numbers are MillingViewModel's; the panel places only what it is told.
 */

using System.Windows.Controls;

namespace GrblPilot.App.Features.Milling;

/// <summary>The drawing and the cut settings of the milling page.</summary>
public partial class MillingCutPanel : UserControl
{
    public MillingCutPanel() => InitializeComponent();
}
