/*
 * StepperCalibrationView.xaml.cs - part of ioSender App (WPF)
 *
 * v0.02 / 2026-12-26 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;

namespace GrblPilot.App.Features.Settings;

/// <summary>
/// Steps/mm calibration wizard, hosted inside the controller settings dialog.
/// </summary>
public partial class StepperCalibrationView : UserControl
{
    public StepperCalibrationView() => InitializeComponent();
}
