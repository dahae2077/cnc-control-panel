/*
 * CommitOnEnter.cs - part of ioSender App (WPF)
 *
 * Makes a text box write its value when Enter is pressed, the same way leaving the box does.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GrblPilot.Wpf.App.Controls;

/// <summary>
/// Commit an entry when Enter is pressed, so a field that updates on focus loss also updates on Enter.
/// </summary>
/// <remarks>
/// <para>
/// A box bound with <see cref="System.Windows.Data.UpdateSourceTrigger.LostFocus"/> — which is what a
/// number the operator is still typing wants — only writes back when it is left. Without this, typing a
/// number and pressing Enter looks like nothing happened, and the operator has to click away to make it
/// take; that is exactly the shape of the "I typed it and it did not change" defect.
/// </para>
/// <para>
/// The value is not written on every keystroke, on purpose: typing "100" is one number, and rebuilding
/// the picture and the program for "1" and then "10" on the way is noise the operator has to watch.
/// </para>
/// </remarks>
public static class CommitOnEnter
{
    /// <summary>Set on a text box to make Enter write its value back.</summary>
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled", typeof(bool), typeof(CommitOnEnter),
        new PropertyMetadata(false, OnEnabledChanged));

    public static void SetEnabled(DependencyObject element, bool value) =>
        element.SetValue(EnabledProperty, value);

    public static bool GetEnabled(DependencyObject element) => (bool)element.GetValue(EnabledProperty);

    /// <summary>Wire the box up, or take it back down, as the flag is set and cleared.</summary>
    private static void OnEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not TextBox box)
            return;

        if (e.NewValue is true)
            box.PreviewKeyDown += OnPreviewKeyDown;
        else
            box.PreviewKeyDown -= OnPreviewKeyDown;
    }

    /// <summary>
    /// Write the box's value back, and swallow the key: an Enter that leaves nothing to commit would
    /// otherwise beep inside a single-line box.
    /// </summary>
    private static void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || sender is not TextBox box)
            return;

        box.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        e.Handled = true;
    }
}
