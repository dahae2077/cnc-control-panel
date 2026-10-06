/*
 * MillingWizardView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.Milling;

/// <summary>
/// The milling wizard's page — a small CAM. Everything it does lives in <c>MillingViewModel</c>: the
/// operation, the numbers, the generated program and the button that loads it into the job.
/// </summary>
public partial class MillingWizardView : UserControl
{
    public MillingWizardView() => InitializeComponent();
}
