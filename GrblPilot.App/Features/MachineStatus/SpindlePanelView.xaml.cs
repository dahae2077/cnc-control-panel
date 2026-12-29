using System.Windows;
using System.Windows.Controls;
using GrblPilot.UI.Features.MachineStatus;

namespace GrblPilot.App.Features.MachineStatus;

/// <summary>
/// Spindle RPM stepper/input, RUN/STOP controls, and spindle override stepper.
/// DataContext is <c>StatusViewModel</c>.
/// </summary>
public partial class SpindlePanelView : UserControl
{
    public SpindlePanelView() => InitializeComponent();

    private void OnRpmLostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is StatusViewModel vm)
            vm.CommitSpindleSpeedTextCommand.Execute(RpmInputBox.Text);
    }
}
