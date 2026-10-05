/*
 * StepperCalibrationView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.Wpf.App.Features.ToolWindows;

/// <summary>
/// Steps/mm calibration wizard, hosted in a dialog by <c>WindowService</c>.
/// </summary>
public partial class StepperCalibrationView : UserControl
{
    public StepperCalibrationView() => InitializeComponent();
}
