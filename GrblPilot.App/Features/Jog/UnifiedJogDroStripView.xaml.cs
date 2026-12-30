using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GrblPilot.UI.Shell;

namespace GrblPilot.App.Features.Jog;

/// <summary>
/// Unified 6-axis Jog &amp; DRO inline strip widget (Strategy 1).
/// DataContext is the shell <c>MainViewModel</c> (binds <c>Status</c> and <c>Jog</c>).
/// </summary>
public partial class UnifiedJogDroStripView : UserControl
{
    public UnifiedJogDroStripView() => InitializeComponent();

    private void CustomStepInlineBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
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

    private void CustomStepInlineBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;

        if (e.Key == Key.Enter)
        {
            vm.Jog.CommitEditCustomStepCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.Jog.CancelEditCustomStepCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void CustomStepInlineBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.Jog.IsEditingCustomStep)
            vm.Jog.CommitEditCustomStepCommand.Execute(null);
    }

    private void CustomFeedInlineBox_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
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

    private void CustomFeedInlineBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;

        if (e.Key == Key.Enter)
        {
            vm.Jog.CommitEditCustomFeedCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            vm.Jog.CancelEditCustomFeedCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void CustomFeedInlineBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.Jog.IsEditingCustomFeed)
            vm.Jog.CommitEditCustomFeedCommand.Execute(null);
    }
}
