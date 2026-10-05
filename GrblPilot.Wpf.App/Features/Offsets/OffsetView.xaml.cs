/*
 * OffsetView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Offsets;

/// <summary>
/// Coordinate system offsets (G54-G59, G92, G28, G30): the stored values on the left, the current
/// position on the right.
/// </summary>
public partial class OffsetView : UserControl
{
    public OffsetView() => InitializeComponent();
}
