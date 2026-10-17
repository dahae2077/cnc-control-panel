/*
 * LatheCutPanel.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.App.Features.Lathe;

/// <summary>
/// The console's cut: the figure with its dimension boxes, the settings every cut shares, and what the
/// chosen action reads. Everything it does lives in <c>LatheViewModel</c> and the parts it holds.
/// </summary>
public partial class LatheCutPanel : UserControl
{
    public LatheCutPanel() => InitializeComponent();
}
