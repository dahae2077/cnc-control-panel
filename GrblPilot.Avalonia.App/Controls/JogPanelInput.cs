/*
 * JogPanelInput.cs - part of ioSender App (Avalonia)
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GrblPilot.UI.Features.Jog;

namespace GrblPilot.Avalonia.App.Controls;

/// <summary>
/// Makes a jog panel the owner of the keyboard. Clicking the panel focuses it — except onto a
/// control that needs the keyboard itself, such as the step selector or the feed rate box —
/// and while it has focus the arrow keys jog X and Y and Page Up / Page Down jog Z. Press
/// starts, release stops, the same contract as the <see cref="JogButton"/>s.
/// <para>
/// Focus is what arms the keys: the panel takes them only when it is the focused element, so
/// typing a program or picking a step can never move the machine, and losing focus (or the
/// focus staying on a text box inside the panel) stops a jog in progress.
/// </para>
/// </summary>
public static class JogPanelInput
{
    /// <summary>The jog ViewModel the panel drives; <c>null</c> (the default) turns it off.</summary>
    public static readonly AttachedProperty<JogViewModel?> TargetProperty =
        AvaloniaProperty.RegisterAttached<Control, JogViewModel?>("Target", typeof(JogPanelInput));

    private static readonly Dictionary<Key, Func<JogViewModel, ICommand>> JogKeys = new()
    {
        [Key.Left] = jog => jog.JogXMinusCommand,
        [Key.Right] = jog => jog.JogXPlusCommand,
        [Key.Down] = jog => jog.JogYMinusCommand,
        [Key.Up] = jog => jog.JogYPlusCommand,
        [Key.PageDown] = jog => jog.JogZMinusCommand,
        [Key.PageUp] = jog => jog.JogZPlusCommand,
    };

    static JogPanelInput()
    {
        TargetProperty.Changed.AddClassHandler<Control>(OnTargetChanged);
    }

    public static JogViewModel? GetTarget(Control panel) => panel.GetValue(TargetProperty);

    public static void SetTarget(Control panel, JogViewModel? value) => panel.SetValue(TargetProperty, value);

    /// <summary>The command a jog key runs, or <c>null</c> when the key is not a jog key.</summary>
    public static ICommand? CommandForKey(JogViewModel jog, Key key) =>
        JogKeys.TryGetValue(key, out var select) ? select(jog) : null;

    /// <summary>
    /// True when the focused element — or a parent of it up to <paramref name="boundary"/> —
    /// uses the arrow keys itself, so the panel must leave them alone even while it is the
    /// focused element's ancestor.
    /// </summary>
    public static bool FocusedControlOwnsArrowKeys(IInputElement? focused, Visual? boundary = null)
    {
        for (Visual? visual = focused as Visual;
             visual is not null && !ReferenceEquals(visual, boundary);
             visual = visual.GetVisualParent())
        {
            if (visual is TextBox or NumericUpDown or ComboBox or DataGrid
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
    public static bool PanelOwnsTheKeyboard(Control panel) =>
        panel.IsFocused
        && !FocusedControlOwnsArrowKeys(
            TopLevel.GetTopLevel(panel)?.FocusManager?.GetFocusedElement(), boundary: panel);

    private static void OnTargetChanged(Control panel, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.OldValue is JogViewModel)
        {
            panel.RemoveHandler(InputElement.PointerPressedEvent, OnPointerPressed);
            panel.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            panel.RemoveHandler(InputElement.KeyUpEvent, OnKeyUp);
            panel.RemoveHandler(InputElement.LostFocusEvent, OnLostFocus);
        }

        if (args.NewValue is JogViewModel)
        {
            panel.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Bubble);
            panel.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble);
            panel.AddHandler(InputElement.KeyUpEvent, OnKeyUp, RoutingStrategies.Bubble);
            panel.AddHandler(InputElement.LostFocusEvent, OnLostFocus, RoutingStrategies.Bubble);
        }
    }

    /// <summary>
    /// Taking focus on a press is what lets the operator switch back to keyboard jogging after
    /// using the panel's own controls — and clicking a jog button does the same, since those
    /// buttons never take focus themselves.
    /// </summary>
    private static void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control panel && !KeepsItsOwnKeyboard(e.Source as IInputElement))
            panel.Focus();
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control panel || e.Handled || !PanelOwnsTheKeyboard(panel))
            return;

        if (GetTarget(panel) is { } jog && CommandForKey(jog, e.Key) is { } command)
        {
            e.Handled = true;
            command.Execute(null);
        }
    }

    private static void OnKeyUp(object? sender, KeyEventArgs e)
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
    /// A jog must never be left running: without focus the key-up that would end it goes
    /// somewhere else, so leaving the panel ends it here.
    /// </summary>
    private static void OnLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control panel && GetTarget(panel) is { } jog)
            jog.JogStopCommand.Execute(null);
    }

    /// <summary>
    /// True when a press landed in a control whose own keyboard use must not be disturbed — the
    /// step selector and the feed rate box need the keys to pick a value and move a caret. A
    /// press anywhere else in the panel (its background, a jog button, Cancel) hands the
    /// keyboard to the panel instead.
    /// </summary>
    public static bool KeepsItsOwnKeyboard(IInputElement? pressed)
    {
        for (Visual? visual = pressed as Visual;
             visual is not null;
             visual = visual.GetVisualParent())
        {
            if (visual is TextBox or NumericUpDown or ComboBox)
                return true;
        }

        return false;
    }
}
