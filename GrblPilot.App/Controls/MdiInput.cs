/*
 * MdiInput.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GrblPilot.UI.Features.Mdi;

namespace GrblPilot.App.Controls;

/// <summary>
/// Gives the MDI box its command line manners: ↑ and ↓ walk back and forward through the commands
/// sent from there, Tab takes the completion hint into the box, Enter sends what has been typed,
/// and Shift+Enter inserts a new line.
/// <para>
/// The keys are taken on the way down (the preview route in WPF), so neither the text box's own key
/// handling nor focus navigation can consume them first. Anything with a modifier other than
/// Shift+Enter is left alone — Shift+Tab still walks focus backwards.
/// </para>
/// </summary>
public static class MdiInput
{
    /// <summary>The MDI ViewModel whose history and hint the keys drive.</summary>
    public static readonly DependencyProperty TargetProperty =
        DependencyProperty.RegisterAttached("Target", typeof(MDIViewModel), typeof(MdiInput),
            new PropertyMetadata(null, OnTargetChanged));

    private static readonly Dictionary<Key, Func<MDIViewModel, ICommand>> Keys = new()
    {
        [Key.Up] = mdi => mdi.RecallPreviousCommand,
        [Key.Down] = mdi => mdi.RecallNextCommand,
        [Key.Tab] = mdi => mdi.AcceptSuggestionCommand,
    };

    /// <summary>Stored so <c>RemoveHandler</c> can find the same instance again.</summary>
    private static readonly KeyEventHandler KeyDownHandler = OnKeyDown;

    /// <summary>The MDI ViewModel attached to an input box.</summary>
    public static MDIViewModel? GetTarget(DependencyObject input) =>
        (MDIViewModel?)input.GetValue(TargetProperty);

    /// <summary>Attaches (or detaches) the MDI keys on an input box.</summary>
    public static void SetTarget(DependencyObject input, MDIViewModel? value) =>
        input.SetValue(TargetProperty, value);

    /// <summary>The command a key runs, or <c>null</c> when the key has nothing to do with MDI.</summary>
    public static ICommand? CommandForKey(MDIViewModel mdi, Key key) =>
        Keys.TryGetValue(key, out var select) ? select(mdi) : null;

    /// <summary>True when the caret is on the first line — where ↑ belongs to the history.</summary>
    private static bool IsOnFirstLine(string text, int caretIndex) =>
        !text[..Caret(text, caretIndex)].Contains('\n');

    /// <summary>True when the caret is on the last line — where ↓ belongs to the history.</summary>
    private static bool IsOnLastLine(string text, int caretIndex) =>
        !text[Caret(text, caretIndex)..].Contains('\n');

    private static int Caret(string text, int caretIndex) => Math.Clamp(caretIndex, 0, text.Length);

    /// <summary>Inserts a new line at the caret (replacing any selection) and places the caret after it.</summary>
    private static void InsertNewLine(TextBox input)
    {
        if (input.IsReadOnly)
            return;

        int start = input.SelectionStart;
        string nl = Environment.NewLine;
        input.SelectedText = nl;
        input.SelectionStart = start + nl.Length;
        input.SelectionLength = 0;
    }

    private static void OnTargetChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not UIElement input)
            return;

        input.RemoveHandler(UIElement.PreviewKeyDownEvent, KeyDownHandler);

        if (args.NewValue is MDIViewModel)
            input.AddHandler(UIElement.PreviewKeyDownEvent, KeyDownHandler);
    }

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox input || e.Handled)
            return;

        if (GetTarget(input) is not { } mdi)
            return;

        ModifierKeys modifiers = Keyboard.Modifiers;

        if (e.Key == Key.Enter)
        {
            if (modifiers == ModifierKeys.Shift)
            {
                e.Handled = true;
                InsertNewLine(input);
                return;
            }

            if (modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                if (!string.IsNullOrWhiteSpace(input.Text))
                    mdi.SendMDICommand.Execute(null);
                return;
            }

            return;
        }

        if (modifiers != ModifierKeys.None)
            return;

        string text = input.Text ?? string.Empty;

        // ↑/↓ belong to the caret while a multi-line command is being written: only at the ends of the
        // text do they walk the command history.
        bool acts = e.Key switch
        {
            Key.Tab => true,
            Key.Up => IsOnFirstLine(text, input.CaretIndex),
            Key.Down => IsOnLastLine(text, input.CaretIndex),
            _ => false,
        };

        if (acts && CommandForKey(mdi, e.Key) is { } command)
        {
            e.Handled = true;
            command.Execute(null);
            MoveCaretToEnd(input);
        }
    }

    /// <summary>Recalling or completing replaces the whole text, so the caret belongs at its end.</summary>
    private static void MoveCaretToEnd(TextBox input) => input.CaretIndex = input.Text?.Length ?? 0;
}
