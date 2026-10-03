/*
 * JogKeyboard.cs - part of ioSender App (Avalonia)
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
using GrblPilot.UI.ViewModels;

namespace GrblPilot.Avalonia.App.Controls;

/// <summary>
/// Keyboard jogging for the window it is attached to: arrow keys jog X and Y, Page Up and
/// Page Down jog Z. Press starts, release stops, exactly like the <see cref="JogButton"/>s,
/// and the same ViewModel commands drive both.
/// <para>
/// The keys are deliberately ignored while a text box has focus, and any key another control
/// already handled is left alone: typing a program must never move the machine.
/// </para>
/// </summary>
public static class JogKeyboard
{
    /// <summary>The jog ViewModel the keys drive; <c>null</c> (the default) disables them.</summary>
    public static readonly AttachedProperty<JogViewModel?> TargetProperty =
        AvaloniaProperty.RegisterAttached<Window, JogViewModel?>("Target", typeof(JogKeyboard));

    private static readonly Dictionary<Key, Func<JogViewModel, ICommand>> JogKeys = new()
    {
        [Key.Left] = jog => jog.JogXMinusCommand,
        [Key.Right] = jog => jog.JogXPlusCommand,
        [Key.Down] = jog => jog.JogYMinusCommand,
        [Key.Up] = jog => jog.JogYPlusCommand,
        [Key.PageDown] = jog => jog.JogZMinusCommand,
        [Key.PageUp] = jog => jog.JogZPlusCommand,
    };

    static JogKeyboard()
    {
        TargetProperty.Changed.AddClassHandler<Window>(OnTargetChanged);
    }

    public static JogViewModel? GetTarget(Window window) => window.GetValue(TargetProperty);

    public static void SetTarget(Window window, JogViewModel? value) => window.SetValue(TargetProperty, value);

    /// <summary>The command a jog key runs, or <c>null</c> when the key is not a jog key.</summary>
    public static ICommand? CommandForKey(JogViewModel jog, Key key) =>
        JogKeys.TryGetValue(key, out var select) ? select(jog) : null;

    /// <summary>
    /// True while the focused element — or one of its parents — uses the arrow keys itself.
    /// Typing a program, walking a program listing and moving an override slider all have to
    /// keep working: a stolen key here would move a real machine instead.
    /// </summary>
    public static bool FocusedControlOwnsArrowKeys(IInputElement? focused)
    {
        for (Visual? visual = focused as Visual;
             visual is not null;
             visual = visual.GetVisualParent())
        {
            if (visual is TextBox or NumericUpDown or ComboBox or DataGrid
                or ListBox or TreeView or Slider or ScrollViewer)
                return true;
        }

        return false;
    }

    private static void OnTargetChanged(Window window, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.OldValue is JogViewModel)
        {
            window.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            window.RemoveHandler(InputElement.KeyUpEvent, OnKeyUp);
        }

        if (args.NewValue is JogViewModel)
        {
            // Tunnel: the window has to see the key before the keyboard navigation handler
            // turns an arrow key into a focus move and swallows it. The controls that own the
            // arrow keys are skipped by FocusedControlOwnsArrowKeys instead.
            window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
            window.AddHandler(InputElement.KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel);
        }
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Window window || e.Handled
            || FocusedControlOwnsArrowKeys(window.FocusManager?.GetFocusedElement()))
            return;

        if (GetTarget(window) is { } jog && CommandForKey(jog, e.Key) is { } command)
        {
            e.Handled = true;   // the jog keys belong to the machine, not to focus navigation
            command.Execute(null);
        }
    }

    private static void OnKeyUp(object? sender, KeyEventArgs e)
    {
        if (sender is not Window window || e.Handled
            || FocusedControlOwnsArrowKeys(window.FocusManager?.GetFocusedElement()))
            return;

        if (GetTarget(window) is { } jog && CommandForKey(jog, e.Key) is not null)
        {
            e.Handled = true;
            jog.JogStopCommand.Execute(null);
        }
    }
}
