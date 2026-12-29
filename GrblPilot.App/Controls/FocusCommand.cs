using System.Windows;
using System.Windows.Input;

namespace GrblPilot.App.Controls;

/// <summary>
/// Executes a bound <see cref="ICommand"/> when the attached element receives keyboard focus.
/// </summary>
public static class FocusCommand
{
    public static readonly DependencyProperty CommandProperty = DependencyProperty.RegisterAttached(
        "Command", typeof(ICommand), typeof(FocusCommand),
        new PropertyMetadata(null, OnCommandChanged));

    public static readonly DependencyProperty CommandParameterProperty = DependencyProperty.RegisterAttached(
        "CommandParameter", typeof(object), typeof(FocusCommand),
        new PropertyMetadata(null));

    public static void SetCommand(DependencyObject element, ICommand? value) =>
        element.SetValue(CommandProperty, value);

    public static ICommand? GetCommand(DependencyObject element) =>
        (ICommand?)element.GetValue(CommandProperty);

    public static void SetCommandParameter(DependencyObject element, object? value) =>
        element.SetValue(CommandParameterProperty, value);

    public static object? GetCommandParameter(DependencyObject element) =>
        element.GetValue(CommandParameterProperty);

    private static void OnCommandChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not UIElement uiElement)
            return;

        uiElement.GotKeyboardFocus -= OnGotKeyboardFocus;
        if (e.NewValue is ICommand)
            uiElement.GotKeyboardFocus += OnGotKeyboardFocus;
    }

    private static void OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not DependencyObject element)
            return;

        var command = GetCommand(element);
        var parameter = GetCommandParameter(element);
        if (command is not null && command.CanExecute(parameter))
            command.Execute(parameter);
    }
}
