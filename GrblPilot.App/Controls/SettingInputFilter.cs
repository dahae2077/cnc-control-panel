/*
 * SettingInputFilter.cs - part of GrblPilot App (WPF)
 *
 * Attached behavior constraining controller-setting TextBoxes to Integer, Decimal,
 * or free Text input based on GrblSettingValueKind.
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GrblPilot.Core.Grbl;

namespace GrblPilot.App.Controls;

/// <summary>
/// Filters typing and paste operations on a <see cref="TextBox"/> according to a setting's
/// <see cref="GrblSettingValueKind"/> (e.g. blocking decimal points on integer settings such
/// as <c>$150–$155</c> microsteps, <c>$1</c> idle delay, or port numbers).
/// </summary>
public static class SettingInputFilter
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.RegisterAttached(
        "Kind",
        typeof(GrblSettingValueKind),
        typeof(SettingInputFilter),
        new PropertyMetadata(GrblSettingValueKind.Text, OnKindChanged));

    public static readonly DependencyProperty AllowsNegativeProperty = DependencyProperty.RegisterAttached(
        "AllowsNegative",
        typeof(bool),
        typeof(SettingInputFilter),
        new PropertyMetadata(false));

    public static GrblSettingValueKind GetKind(DependencyObject element) =>
        (GrblSettingValueKind)element.GetValue(KindProperty);

    public static void SetKind(DependencyObject element, GrblSettingValueKind value) =>
        element.SetValue(KindProperty, value);

    public static bool GetAllowsNegative(DependencyObject element) =>
        (bool)element.GetValue(AllowsNegativeProperty);

    public static void SetAllowsNegative(DependencyObject element, bool value) =>
        element.SetValue(AllowsNegativeProperty, value);

    private static void OnKindChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox textBox)
            return;

        textBox.PreviewTextInput -= OnPreviewTextInput;
        DataObject.RemovePastingHandler(textBox, OnPasting);

        var kind = (GrblSettingValueKind)e.NewValue;
        bool isNumeric = kind is GrblSettingValueKind.Integer or GrblSettingValueKind.Decimal;
        InputMethod.SetIsInputMethodEnabled(textBox, !isNumeric);

        if (isNumeric)
        {
            textBox.PreviewTextInput += OnPreviewTextInput;
            DataObject.AddPastingHandler(textBox, OnPasting);
        }
    }

    private static void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not TextBox textBox)
            return;

        string candidate = BuildCandidateText(textBox, e.Text);
        if (!IsValidPartialInput(candidate, GetKind(textBox), GetAllowsNegative(textBox)))
            e.Handled = true;
    }

    private static void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (sender is not TextBox textBox)
            return;

        if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText))
        {
            e.CancelCommand();
            return;
        }

        string pasted = (e.DataObject.GetData(DataFormats.UnicodeText) as string ?? string.Empty).Trim();
        string candidate = BuildCandidateText(textBox, pasted);
        if (!IsValidPartialInput(candidate, GetKind(textBox), GetAllowsNegative(textBox)))
            e.CancelCommand();
    }

    private static string BuildCandidateText(TextBox textBox, string insertion)
    {
        string current = textBox.Text ?? string.Empty;
        int start = textBox.SelectionStart;
        int length = textBox.SelectionLength;
        if (start < 0 || start > current.Length)
            start = current.Length;
        if (start + length > current.Length)
            length = current.Length - start;

        return current.Remove(start, length).Insert(start, insertion);
    }

    /// <summary>Validates intermediate text while typing into a numeric setting box.</summary>
    public static bool IsValidPartialInput(string text, GrblSettingValueKind kind, bool allowsNegative)
    {
        if (kind == GrblSettingValueKind.Text || text.Length == 0)
            return true;

        bool seenDot = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c >= '0' && c <= '9')
                continue;

            if (c == '-' && allowsNegative && i == 0)
                continue;

            if (c == '.' && kind == GrblSettingValueKind.Decimal && !seenDot)
            {
                seenDot = true;
                continue;
            }

            return false;
        }

        return true;
    }
}
