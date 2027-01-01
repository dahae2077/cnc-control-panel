using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GrblPilot.UI.Features.MachineStatus;

namespace GrblPilot.App.Features.MachineStatus;

/// <summary>
/// Spindle RPM slider with inline tap-to-edit value and RUN/STOP toggle.
/// DataContext is <c>StatusViewModel</c>.
/// </summary>
public partial class SpindlePanelView : UserControl
{
    public SpindlePanelView() => InitializeComponent();

    private void SpindleSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is StatusViewModel vm && vm.IsEditingCustomSpindleRpm)
            vm.CancelEditCustomSpindleRpmCommand.Execute(null);
    }

    private void SpindleSlider_PreviewTouchDown(object? sender, TouchEventArgs e)
    {
        if (DataContext is StatusViewModel vm && vm.IsEditingCustomSpindleRpm)
            vm.CancelEditCustomSpindleRpmCommand.Execute(null);
    }

    private void RpmInputBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && sender is TextBox box)
        {
            Dispatcher.BeginInvoke(() =>
            {
                box.Focus();
                box.SelectAll();
            });
        }
    }

    private void RpmInputBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not StatusViewModel vm)
            return;

        if (e.Key == Key.Enter)
        {
            vm.CommitEditCustomSpindleRpmCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.CancelEditCustomSpindleRpmCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void RpmInputBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is StatusViewModel vm && vm.IsEditingCustomSpindleRpm)
            vm.CommitEditCustomSpindleRpmCommand.Execute(null);
    }
}
