/*
 * JogPanelInput.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrblPilot.UI.Features.Jog;

namespace GrblPilot.App.Controls;

/// <summary>
/// Makes a jog panel the owner of the keyboard. Clicking the panel focuses it — except onto a control
/// that needs the keyboard itself, such as the step selector or the feed rate box — and while it has
/// focus the arrow keys jog X and Y and Page Up / Page Down jog Z. Press starts, release stops, the
/// same contract as the <see cref="JogButton"/>s.
/// <para>
/// Focus is what arms the keys: the panel takes them only when it is the focused element, so typing a
/// program or picking a step can never move the machine, and losing focus (or the focus staying on a
/// text box inside the panel) stops a jog in progress.
/// </para>
/// </summary>
public static class JogPanelInput
{
    /// <summary>The jog ViewModel the panel drives; <c>null</c> (the default) turns it off.</summary>
    public static readonly DependencyProperty TargetProperty =
        DependencyProperty.RegisterAttached("Target", typeof(JogViewModel), typeof(JogPanelInput),
            new PropertyMetadata(null, OnTargetChanged));

    /// <summary>
    /// Marks a jog panel that is <b>inside another one</b> — the probing dialog carries the panel so
    /// the operator can move between probes. The probing entry is hidden there: it would open a
    /// second probing dialog on top of the one it was pressed in.
    /// </summary>
    public static readonly DependencyProperty EmbeddedProperty =
        DependencyProperty.RegisterAttached("Embedded", typeof(bool), typeof(JogPanelInput),
            new PropertyMetadata(false));

    /// <summary>Whether the panel is hosted inside another surface rather than standing alone.</summary>
    public static bool GetEmbedded(DependencyObject panel) => (bool)panel.GetValue(EmbeddedProperty);

    /// <summary>Marks (or unmarks) a jog panel as embedded — see <see cref="EmbeddedProperty"/>.</summary>
    public static void SetEmbedded(DependencyObject panel, bool value) =>
        panel.SetValue(EmbeddedProperty, value);

    private static readonly Dictionary<Key, Func<JogViewModel, ICommand>> JogKeys = new()
    {
        [Key.Left] = jog => jog.JogXMinusCommand,
        [Key.Right] = jog => jog.JogXPlusCommand,
        [Key.Down] = jog => jog.JogYMinusCommand,
        [Key.Up] = jog => jog.JogYPlusCommand,
        [Key.PageDown] = jog => jog.JogZMinusCommand,
        [Key.PageUp] = jog => jog.JogZPlusCommand,
    };

    // Stored delegates: RemoveHandler only finds the handler it was given.
    private static readonly MouseButtonEventHandler MouseDownHandler = OnMouseDown;
    private static readonly KeyEventHandler KeyDownHandler = OnKeyDown;
    private static readonly KeyEventHandler KeyUpHandler = OnKeyUp;
    private static readonly RoutedEventHandler LostFocusHandler = OnLostFocus;

    /// <summary>The jog ViewModel attached to a panel.</summary>
    public static JogViewModel? GetTarget(DependencyObject panel) =>
        (JogViewModel?)panel.GetValue(TargetProperty);

    /// <summary>Attaches (or detaches) the jog keys and focus behaviour on a panel.</summary>
    public static void SetTarget(DependencyObject panel, JogViewModel? value) =>
        panel.SetValue(TargetProperty, value);

    /// <summary>The command a jog key runs, or <c>null</c> when the key is not a jog key.</summary>
    public static ICommand? CommandForKey(JogViewModel jog, Key key) =>
        JogKeys.TryGetValue(key, out var select) ? select(jog) : null;

    /// <summary>
    /// True when the focused element — or a parent of it up to <paramref name="boundary"/> — uses the
    /// arrow keys itself, so the panel must leave them alone even while it is the focused element's
    /// ancestor.
    /// </summary>
    /// <remarks>
    /// Avalonia's <c>NumericUpDown</c> is not in this list because WPF has no such control; the shared
    /// <c>NumericField</c> belongs here when it arrives.
    /// </remarks>
    private static DependencyObject? VisualOrLogicalParent(DependencyObject element)
    {
        // A ComboBox dropdown lives in a separate PopupRoot visual tree, so VisualTreeHelper.GetParent
        // stops before reaching the owning ComboBox. Falling back to the logical parent crosses that
        // boundary (and also handles non-Visual content elements such as Run).
        DependencyObject? parent = element is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(element)
            : null;
        return parent ?? LogicalTreeHelper.GetParent(element);
    }

    private static bool FocusedControlOwnsArrowKeys(DependencyObject? focused, DependencyObject? boundary = null)
    {
        for (DependencyObject? element = focused;
             element is not null && !ReferenceEquals(element, boundary);
             element = VisualOrLogicalParent(element))
        {
            if (element is TextBox or ComboBox or ComboBoxItem or DataGrid
                or ListBox or TreeView or Slider or ScrollViewer)
                return true;
        }

        return false;
    }

    /// <summary>
    /// True while the panel itself has the keyboard and no control inside it wants the keys.
    /// <para>
    /// The search stops at the panel: the ScrollViewer the panel is scrolled in, and every other
    /// ancestor above it, cannot take keys the panel gets as the focused element.
    /// </para>
    /// </summary>
    private static bool PanelOwnsTheKeyboard(Control panel) =>
        panel.IsFocused
        && !FocusedControlOwnsArrowKeys(Keyboard.FocusedElement as DependencyObject, boundary: panel);

    /// <summary>
    /// True when a press landed in a control whose own keyboard use must not be disturbed — the step
    /// selector and the feed rate box need the keys to pick a value and move a caret. A press anywhere
    /// else in the panel (its background, a jog button, Cancel) hands the keyboard to the panel.
    /// </summary>
    private static bool KeepsItsOwnKeyboard(DependencyObject? pressed)
    {
        for (DependencyObject? element = pressed; element is not null;
             element = VisualOrLogicalParent(element))
        {
            if (element is TextBox or ComboBox or ComboBoxItem or Slider)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Gives the panel the keyboard for a press that landed on <paramref name="pressed"/> — unless that
    /// press belongs to a control which needs the keys itself (see <see cref="KeepsItsOwnKeyboard"/>).
    /// </summary>
    /// <remarks>
    /// The jog buttons are not focusable, so without this a press on one would leave the keyboard where
    /// it was — the panel would not light up and the arrow keys would not jog, even though the operator
    /// has just tapped the pad.
    /// </remarks>
    internal static void TakeKeyboardFocus(Control panel, DependencyObject? pressed)
    {
        if (!KeepsItsOwnKeyboard(pressed))
            panel.Focus();
    }

    private static void OnTargetChanged(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not UIElement panel)
            return;

        panel.RemoveHandler(UIElement.PreviewMouseLeftButtonDownEvent, MouseDownHandler);
        panel.RemoveHandler(UIElement.KeyDownEvent, KeyDownHandler);
        panel.RemoveHandler(UIElement.KeyUpEvent, KeyUpHandler);
        panel.RemoveHandler(UIElement.LostFocusEvent, LostFocusHandler);

        if (args.NewValue is JogViewModel)
        {
            // Tunnel (Preview) rather than bubble so focus moves to the panel *before* a JogButton
            // captures the mouse and calls Press() — otherwise a focus bounce during mouse-down can
            // trigger LostFocus/LostMouseCapture and immediately cancel the jog right after start.
            panel.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent, MouseDownHandler, handledEventsToo: true);
            panel.AddHandler(UIElement.KeyDownEvent, KeyDownHandler);
            panel.AddHandler(UIElement.KeyUpEvent, KeyUpHandler);
            panel.AddHandler(UIElement.LostFocusEvent, LostFocusHandler);
        }
    }

    /// <summary>
    /// Taking focus on a press is what lets the operator switch back to keyboard jogging after using
    /// the panel's own controls — and clicking a jog button does the same, since those buttons never
    /// take focus themselves. The handler also runs for presses a child has already handled (a button
    /// marks its own mouse-down handled), which is the case that matters here.
    /// </summary>
    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is Control panel)
            TakeKeyboardFocus(panel, e.OriginalSource as DependencyObject);
    }

    private static void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not Control panel || e.Handled || !PanelOwnsTheKeyboard(panel))
            return;

        if (GetTarget(panel) is { } jog && CommandForKey(jog, e.Key) is { } command)
        {
            e.Handled = true;
            command.Execute(null);
        }
    }

    private static void OnKeyUp(object sender, KeyEventArgs e)
    {
        if (sender is not Control panel || e.Handled || !PanelOwnsTheKeyboard(panel))
            return;

        if (GetTarget(panel) is { } jog && CommandForKey(jog, e.Key) is not null)
        {
            e.Handled = true;
            jog.JogStopCommand.Execute(null);
        }
    }

    /// <summary>
    /// A jog must never be left running: without focus the key-up that would end it goes somewhere
    /// else, so leaving the panel ends it here.
    /// </summary>
    private static void OnLostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is Control panel && GetTarget(panel) is { } jog)
            jog.JogStopCommand.Execute(null);
    }
}
