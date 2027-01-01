using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrblPilot.UI.Shell;

namespace GrblPilot.App.Features.Jog;

/// <summary>
/// Unified 6-axis Jog &amp; DRO inline strip widget (Strategy 1).
/// DataContext is the shell <c>MainViewModel</c> (binds <c>Status</c> and <c>Jog</c>).
/// </summary>
public partial class UnifiedJogDroStripView : UserControl
{
    private const double DroNaturalWidth = 207.0;
    private const double DroMinScale = 0.55;
    private const double DroMaxScale = 2.2;

    public UnifiedJogDroStripView() => InitializeComponent();

    private void DroWell_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not Button button || button.Content is not FrameworkElement content)
            return;

        double availableWidth = button.ActualWidth - 4.0;
        if (availableWidth <= 0 || double.IsNaN(availableWidth))
            return;

        double scale = Math.Clamp(availableWidth / DroNaturalWidth, DroMinScale, DroMaxScale);

        if (content.LayoutTransform is ScaleTransform existing)
        {
            if (Math.Abs(existing.ScaleX - scale) > 0.005 || Math.Abs(existing.ScaleY - scale) > 0.005)
            {
                existing.ScaleX = scale;
                existing.ScaleY = scale;
            }
        }
        else
        {
            content.LayoutTransform = new ScaleTransform(scale, scale);
        }
    }

    private void StepSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.Jog.IsEditingCustomStep)
            vm.Jog.CancelEditCustomStepCommand.Execute(null);
    }

    private void StepSlider_PreviewTouchDown(object? sender, TouchEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.Jog.IsEditingCustomStep)
            vm.Jog.CancelEditCustomStepCommand.Execute(null);
    }

    private void FeedSlider_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.Jog.IsEditingCustomFeed)
            vm.Jog.CancelEditCustomFeedCommand.Execute(null);
    }

    private void FeedSlider_PreviewTouchDown(object? sender, TouchEventArgs e)
    {
        if (DataContext is MainViewModel vm && vm.Jog.IsEditingCustomFeed)
            vm.Jog.CancelEditCustomFeedCommand.Execute(null);
    }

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
