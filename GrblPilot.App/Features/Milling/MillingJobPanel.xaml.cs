/*
 * MillingJobPanel.xaml.cs - part of ioSender App (WPF)
 *
 * The milling page's job card and its list. The rows come from MillingViewModel; a row's buttons send
 * their place back to it, because the list is rebuilt whole on every change.
 */

using System.Windows.Controls;

namespace GrblPilot.App.Features.Milling;

/// <summary>The job — every operation on the one block — and the list that reorders and edits it.</summary>
public partial class MillingJobPanel : UserControl
{
    public MillingJobPanel() => InitializeComponent();
}
