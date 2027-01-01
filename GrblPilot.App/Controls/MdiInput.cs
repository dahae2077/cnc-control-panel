/*
 * MdiInput.cs - part of ioSender App (WPF)
 *
 * v0.02 / 2026-12-30 / Io Engineering (Terje Io)
 */

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GrblPilot.Core.GCode.Editing;
using GrblPilot.UI.Features.Mdi;

namespace GrblPilot.App.Controls;

/// <summary>
/// Gives the MDI box its command line manners: ↑ and ↓ walk back and forward through the commands
/// sent from there, Tab takes the completion hint into the box, and Enter sends what has been typed.
/// Also provides live GCode syntax highlighting (via an overlaid <see cref="TextBlock"/>) and
/// automatic word spacing while typing.
/// <para>
/// The keys are taken on the way down (the preview route in WPF), so neither the text box's own key
/// handling nor focus navigation can consume them first. Anything with a modifier is left alone —
/// Shift+Tab still walks focus backwards.
/// </para>
/// </summary>
public static class MdiInput
{
    /// <summary>The MDI ViewModel whose history and hint the keys drive.</summary>
    public static readonly DependencyProperty TargetProperty =
        DependencyProperty.RegisterAttached("Target", typeof(MDIViewModel), typeof(MdiInput),
            new PropertyMetadata(null, OnTargetChanged));

    /// <summary>Optional overlay <see cref="TextBlock"/> that renders syntax-highlighted text.</summary>
    public static readonly DependencyProperty SyntaxOverlayProperty =
        DependencyProperty.RegisterAttached("SyntaxOverlay", typeof(TextBlock), typeof(MdiInput),
            new PropertyMetadata(null, OnSyntaxOverlayChanged));

    /// <summary>Optional overlay <see cref="TextBlock"/> that renders IntelliSense-style ghost completion text.</summary>
    public static readonly DependencyProperty GhostOverlayProperty =
        DependencyProperty.RegisterAttached("GhostOverlay", typeof(TextBlock), typeof(MdiInput),
            new PropertyMetadata(null, OnGhostChanged));

    /// <summary>The current inline completion candidate (bound to <see cref="MDIViewModel.Suggestion"/>).</summary>
    public static readonly DependencyProperty SuggestionTextProperty =
        DependencyProperty.RegisterAttached("SuggestionText", typeof(string), typeof(MdiInput),
            new PropertyMetadata(string.Empty, OnGhostChanged));

    /// <summary>Enables automatic spacing between jammed GCode words while typing.</summary>
    public static readonly DependencyProperty AutoSpaceProperty =
        DependencyProperty.RegisterAttached("AutoSpace", typeof(bool), typeof(MdiInput),
            new PropertyMetadata(true));

    /// <summary>
    /// Renders a GCode command string into a <see cref="TextBlock"/> with automatic spacing and
    /// syntax highlighting (used for history dropdown items).
    /// </summary>
    public static readonly DependencyProperty SyntaxTextProperty =
        DependencyProperty.RegisterAttached("SyntaxText", typeof(string), typeof(MdiInput),
            new PropertyMetadata(null, OnSyntaxTextChanged));

    private static readonly Dictionary<Key, Func<MDIViewModel, ICommand>> Keys = new()
    {
        [Key.Up] = mdi => mdi.RecallPreviousCommand,
        [Key.Down] = mdi => mdi.RecallNextCommand,
        [Key.Tab] = mdi => mdi.AcceptSuggestionCommand,
    };

    private static readonly ConditionalWeakTable<TextBox, InputState> States = new();

    /// <summary>Stored so <c>RemoveHandler</c> can find the same instance again.</summary>
    private static readonly KeyEventHandler KeyDownHandler = OnKeyDown;

    /// <summary>Stored so <c>RemoveHandler</c> can find the same instance again.</summary>
    private static readonly TextCompositionEventHandler PreviewTextInputHandler = OnPreviewTextInput;

    /// <summary>Stored so <c>RemoveHandler</c> can find the same instance again.</summary>
    private static readonly DataObjectPastingEventHandler PastingHandler = OnPasting;

    /// <summary>Stored so <c>RemoveHandler</c> can find the same instance again.</summary>
    private static readonly KeyboardFocusChangedEventHandler GotFocusHandler = OnGotKeyboardFocus;

    /// <summary>Stored so <c>RemoveHandler</c> can find the same instance again.</summary>
    private static readonly TextChangedEventHandler TextChangedHandler = OnTextChanged;

    /// <summary>Stored so <c>RemoveHandler</c> can find the same instance again.</summary>
    private static readonly ScrollChangedEventHandler ScrollChangedHandler = OnScrollChanged;

    private const int ImeCModeNative = 0x0001;

    [DllImport("imm32.dll")]
    private static extern IntPtr ImmGetContext(IntPtr hWnd);

    [DllImport("imm32.dll")]
    private static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);

    [DllImport("imm32.dll")]
    private static extern bool ImmGetConversionStatus(IntPtr hIMC, out int conversion, out int sentence);

    [DllImport("imm32.dll")]
    private static extern bool ImmSetConversionStatus(IntPtr hIMC, int conversion, int sentence);

    /// <summary>The MDI ViewModel attached to an input box.</summary>
    public static MDIViewModel? GetTarget(DependencyObject input) =>
        (MDIViewModel?)input.GetValue(TargetProperty);

    /// <summary>Attaches (or detaches) the MDI keys on an input box.</summary>
    public static void SetTarget(DependencyObject input, MDIViewModel? value) =>
        input.SetValue(TargetProperty, value);

    /// <summary>The overlay <see cref="TextBlock"/> used for syntax highlighting.</summary>
    public static TextBlock? GetSyntaxOverlay(DependencyObject input) =>
        (TextBlock?)input.GetValue(SyntaxOverlayProperty);

    /// <summary>Attaches (or detaches) a syntax highlighting overlay <see cref="TextBlock"/>.</summary>
    public static void SetSyntaxOverlay(DependencyObject input, TextBlock? value) =>
        input.SetValue(SyntaxOverlayProperty, value);

    /// <summary>The overlay <see cref="TextBlock"/> used for inline ghost completion.</summary>
    public static TextBlock? GetGhostOverlay(DependencyObject input) =>
        (TextBlock?)input.GetValue(GhostOverlayProperty);

    /// <summary>Attaches (or detaches) a ghost completion overlay <see cref="TextBlock"/>.</summary>
    public static void SetGhostOverlay(DependencyObject input, TextBlock? value) =>
        input.SetValue(GhostOverlayProperty, value);

    /// <summary>The inline completion candidate string.</summary>
    public static string? GetSuggestionText(DependencyObject input) =>
        (string?)input.GetValue(SuggestionTextProperty);

    /// <summary>Sets the inline completion candidate string.</summary>
    public static void SetSuggestionText(DependencyObject input, string? value) =>
        input.SetValue(SuggestionTextProperty, value);

    /// <summary>Whether automatic spacing is enabled on an input box.</summary>
    public static bool GetAutoSpace(DependencyObject input) =>
        (bool)input.GetValue(AutoSpaceProperty);

    /// <summary>Enables or disables automatic spacing on an input box.</summary>
    public static void SetAutoSpace(DependencyObject input, bool value) =>
        input.SetValue(AutoSpaceProperty, value);

    /// <summary>Gets the command text rendered with syntax highlighting on a <see cref="TextBlock"/>.</summary>
    public static string? GetSyntaxText(DependencyObject target) =>
        (string?)target.GetValue(SyntaxTextProperty);

    /// <summary>Sets the command text rendered with syntax highlighting on a <see cref="TextBlock"/>.</summary>
    public static void SetSyntaxText(DependencyObject target, string? value) =>
        target.SetValue(SyntaxTextProperty, value);

    /// <summary>The command a key runs, or <c>null</c> when the key has nothing to do with MDI.</summary>
    public static ICommand? CommandForKey(MDIViewModel mdi, Key key) =>
        Keys.TryGetValue(key, out var select) ? select(mdi) : null;

    /// <summary>Maps a <see cref="GCodeSyntaxKind"/> to its theme brush resource key.</summary>
    public static string BrushResourceKeyFor(GCodeSyntaxKind kind) => kind switch
    {
        GCodeSyntaxKind.GCode => "SyntaxGCodeBrush",
        GCodeSyntaxKind.MCode => "SyntaxMCodeBrush",
        GCodeSyntaxKind.AxisX => "AxisXBrush",
        GCodeSyntaxKind.AxisY => "AxisYBrush",
        GCodeSyntaxKind.AxisZ => "AxisZBrush",
        GCodeSyntaxKind.AxisA => "AxisABrush",
        GCodeSyntaxKind.AxisB => "AxisBBrush",
        GCodeSyntaxKind.AxisC => "AxisCBrush",
        GCodeSyntaxKind.AxisOther => "AxisCBrush",
        GCodeSyntaxKind.Parameter => "SyntaxParameterBrush",
        GCodeSyntaxKind.Number => "SyntaxNumberBrush",
        GCodeSyntaxKind.SystemCommand => "SyntaxSystemBrush",
        GCodeSyntaxKind.Variable => "SyntaxVariableBrush",
        GCodeSyntaxKind.Comment => "SyntaxCommentBrush",
        GCodeSyntaxKind.Operator => "SyntaxOperatorBrush",
        GCodeSyntaxKind.Unknown => "SyntaxUnknownBrush",
        _ => "AppTextPrimaryBrush"
    };

    private static void OnTargetChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not UIElement input)
            return;

        input.RemoveHandler(UIElement.PreviewKeyDownEvent, KeyDownHandler);
        input.RemoveHandler(UIElement.PreviewTextInputEvent, PreviewTextInputHandler);
        DataObject.RemovePastingHandler(input, PastingHandler);
        input.RemoveHandler(Keyboard.GotKeyboardFocusEvent, GotFocusHandler);
        input.RemoveHandler(TextBox.TextChangedEvent, TextChangedHandler);
        input.RemoveHandler(ScrollViewer.ScrollChangedEvent, ScrollChangedHandler);

        if (args.NewValue is MDIViewModel)
        {
            InputMethod.SetPreferredImeState(input, InputMethodState.On);
            InputMethod.SetPreferredImeConversionMode(input, ImeConversionModeValues.Alphanumeric);
            input.AddHandler(UIElement.PreviewKeyDownEvent, KeyDownHandler);
            input.AddHandler(UIElement.PreviewTextInputEvent, PreviewTextInputHandler);
            DataObject.AddPastingHandler(input, PastingHandler);
            input.AddHandler(Keyboard.GotKeyboardFocusEvent, GotFocusHandler);
            input.AddHandler(TextBox.TextChangedEvent, TextChangedHandler);
            input.AddHandler(ScrollViewer.ScrollChangedEvent, ScrollChangedHandler);
        }
        else
        {
            input.ClearValue(InputMethod.PreferredImeStateProperty);
            input.ClearValue(InputMethod.PreferredImeConversionModeProperty);
        }
    }

    private static void OnSyntaxOverlayChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not TextBox input)
            return;

        if (args.NewValue is TextBlock overlay)
        {
            if (overlay.RenderTransform is not TranslateTransform)
                overlay.RenderTransform = new TranslateTransform();
            RenderSyntax(overlay, input.Text);
        }
    }

    private static void OnGhostChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not TextBox input)
            return;

        if (GetGhostOverlay(input) is { } ghost)
        {
            if (ghost.RenderTransform is not TranslateTransform)
                ghost.RenderTransform = new TranslateTransform();
            RenderGhost(ghost, input.Text, GetSuggestionText(input));
        }
    }

    private static void OnSyntaxTextChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not TextBlock block)
            return;

        string? raw = args.NewValue as string;
        string formatted = string.IsNullOrEmpty(raw)
            ? string.Empty
            : GCodeFormatter.Format(raw);
        RenderSyntax(block, formatted);
    }

    private static void OnGotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is not UIElement input)
            return;

        SwitchImeToEnglish(input);
        input.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (input.IsKeyboardFocused)
                SwitchImeToEnglish(input);
        });
    }

    /// <summary>
    /// Forces Korean (or other native) IME into alphanumeric (English) mode when entering the MDI box,
    /// while leaving the IME enabled so the operator can still toggle manually if needed.
    /// </summary>
    private static void SwitchImeToEnglish(UIElement input)
    {
        if (InputMethod.Current is { } ime)
        {
            ime.ImeState = InputMethodState.On;
            ime.ImeConversionMode = ImeConversionModeValues.Alphanumeric;
        }

        if (PresentationSource.FromVisual(input) is not HwndSource source || source.Handle == IntPtr.Zero)
            return;

        IntPtr himc = ImmGetContext(source.Handle);
        if (himc == IntPtr.Zero)
            return;

        try
        {
            if (ImmGetConversionStatus(himc, out int conversion, out int sentence))
            {
                int alphanumeric = conversion & ~ImeCModeNative;
                if (alphanumeric != conversion)
                    ImmSetConversionStatus(himc, alphanumeric, sentence);
            }
        }
        finally
        {
            ImmReleaseContext(source.Handle, himc);
        }
    }

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox input || e.Handled)
            return;

        if (GetTarget(input) is not { } mdi)
            return;

        InputState state = States.GetOrCreateValue(input);
        if (e.Key is Key.Back or Key.Delete)
        {
            // Let the operator delete a space without fighting them by re-inserting it immediately.
            state.SuppressAutoSpace = true;
            return;
        }

        ModifierKeys modifiers = Keyboard.Modifiers;

        if (modifiers != ModifierKeys.None)
            return;

        if (e.Key == Key.Space)
        {
            if (!GCodeMdiInputValidator.CanInsert(input.Text, input.SelectionStart, input.SelectionLength, " "))
                e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            if (!mdi.IsSending && !string.IsNullOrWhiteSpace(input.Text))
                mdi.SendMDICommand.Execute(null);
            return;
        }

        if (CommandForKey(mdi, e.Key) is { } command)
        {
            e.Handled = true;
            command.Execute(null);
            MoveCaretToEnd(input);
        }
    }

    private static void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        if (sender is not TextBox input || e.Handled)
            return;

        if (!GCodeMdiInputValidator.CanInsert(input.Text, input.SelectionStart, input.SelectionLength, e.Text))
            e.Handled = true;
    }

    private static void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (sender is not TextBox input)
            return;

        if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText) && !e.DataObject.GetDataPresent(DataFormats.Text))
        {
            e.CancelCommand();
            return;
        }

        string pasted = (e.DataObject.GetData(DataFormats.UnicodeText) as string)
                        ?? (e.DataObject.GetData(DataFormats.Text) as string)
                        ?? string.Empty;

        string normalized = GCodeFormatter.Format(pasted);
        if (!GCodeMdiInputValidator.CanInsert(input.Text, input.SelectionStart, input.SelectionLength, normalized))
        {
            e.CancelCommand();
            return;
        }

        var dataObject = new DataObject();
        dataObject.SetData(DataFormats.UnicodeText, normalized);
        dataObject.SetData(DataFormats.Text, normalized);
        e.DataObject = dataObject;
    }

    private static void OnTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is not TextBox input)
            return;

        InputState state = States.GetOrCreateValue(input);
        if (state.IsFormatting)
            return;

        bool hasInsertion = e.Changes.Any(change => change.AddedLength > 0);
        if (GetAutoSpace(input) && hasInsertion && !state.SuppressAutoSpace)
        {
            string current = input.Text ?? string.Empty;
            GCodeFormatResult formatted = GCodeFormatter.FormatWithCaret(current, input.CaretIndex, preserveWhitespace: true);
            if (!string.Equals(formatted.Text, current, StringComparison.Ordinal))
            {
                state.IsFormatting = true;
                try
                {
                    input.Text = formatted.Text;
                    input.CaretIndex = formatted.CaretIndex;
                }
                finally
                {
                    state.IsFormatting = false;
                }
            }
        }

        state.SuppressAutoSpace = false;

        if (GetSyntaxOverlay(input) is { } overlay)
            RenderSyntax(overlay, input.Text);

        if (GetGhostOverlay(input) is { } ghost)
            RenderGhost(ghost, input.Text, GetSuggestionText(input));
    }

    private static void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (sender is not TextBox input)
            return;

        if (GetSyntaxOverlay(input) is { } overlay)
            ApplyHorizontalOffset(overlay, e.HorizontalOffset);

        if (GetGhostOverlay(input) is { } ghost)
            ApplyHorizontalOffset(ghost, e.HorizontalOffset);
    }

    private static void ApplyHorizontalOffset(TextBlock overlay, double horizontalOffset)
    {
        if (overlay.RenderTransform is TranslateTransform transform)
            transform.X = -horizontalOffset;
        else
            overlay.RenderTransform = new TranslateTransform(-horizontalOffset, 0);
    }

    private static void RenderGhost(TextBlock ghost, string? text, string? suggestion)
    {
        ghost.Inlines.Clear();
        if (string.IsNullOrEmpty(text)
            || string.IsNullOrEmpty(suggestion)
            || suggestion.Length <= text.Length
            || !suggestion.StartsWith(text, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // Invisible prefix reserves the exact monospace width of what the operator has typed.
        ghost.Inlines.Add(new Run(text) { Foreground = Brushes.Transparent });

        var suffix = new Run(suggestion[text.Length..]);
        suffix.SetResourceReference(TextElement.ForegroundProperty, "AppTextPrimaryBrush");
        ghost.Inlines.Add(suffix);
    }

    private static void RenderSyntax(TextBlock overlay, string? text)
    {
        overlay.Inlines.Clear();
        if (string.IsNullOrEmpty(text))
            return;

        IReadOnlyList<GCodeSyntaxSpan> spans = GCodeSyntaxHighlighter.Tokenize(text);
        foreach (GCodeSyntaxSpan span in spans)
        {
            var run = new Run(text.Substring(span.Start, span.Length));
            run.SetResourceReference(TextElement.ForegroundProperty, BrushResourceKeyFor(span.Kind));
            overlay.Inlines.Add(run);
        }
    }

    /// <summary>Recalling or completing replaces the whole text, so the caret belongs at its end.</summary>
    private static void MoveCaretToEnd(TextBox input) => input.CaretIndex = input.Text?.Length ?? 0;

    private sealed class InputState
    {
        public bool IsFormatting;
        public bool SuppressAutoSpace;
    }
}
