/*
 * MillingSetupPanel.xaml.cs - part of ioSender App (WPF)
 *
 * The milling page's left column: operation, stock, material and cutter. Every number it shows and
 * every button it carries belongs to MillingViewModel; the panel owns no logic of its own.
 */

using System.Windows.Controls;

namespace GrblPilot.App.Features.Milling;

/// <summary>The setup column of the milling page — what is cut out of what.</summary>
public partial class MillingSetupPanel : UserControl
{
    public MillingSetupPanel() => InitializeComponent();
}
