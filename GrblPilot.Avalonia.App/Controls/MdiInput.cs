/*
 * MdiInput.cs - part of ioSender App (Avalonia)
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
using GrblPilot.UI.ViewModels;

namespace GrblPilot.Avalonia.App.Controls;

/// <summary>
/// Gives the MDI box its command line manners: ↑ and ↓ walk back and forward through the commands
/// sent from there, and Tab takes the completion hint into the box.
/// <para>
/// The keys are taken on the way down (tunnel), so neither the text box's own key handling nor
/// focus navigation can consume them first. Anything with a modifier is left alone — Shift+Tab
/// still walks focus backwards.
/// </para>
/// </summary>
public static class MdiInput
{
    /// <summary>The MDI ViewModel whose history and hint the keys drive.</summary>
    public static readonly AttachedProperty<MDIViewModel?> TargetProperty =
        AvaloniaProperty.RegisterAttached<Control, MDIViewModel?>("Target", typeof(MdiInput));

    private static readonly Dictionary<Key, Func<MDIViewModel, ICommand>> Keys = new()
    {
        [Key.Up] = mdi => mdi.RecallPreviousCommand,
        [Key.Down] = mdi => mdi.RecallNextCommand,
        [Key.Tab] = mdi => mdi.AcceptSuggestionCommand,
    };

    static MdiInput()
    {
        TargetProperty.Changed.AddClassHandler<Control>(OnTargetChanged);
    }

    public static MDIViewModel? GetTarget(Control input) => input.GetValue(TargetProperty);

    public static void SetTarget(Control input, MDIViewModel? value) => input.SetValue(TargetProperty, value);

    /// <summary>The command a key runs, or <c>null</c> when the key has nothing to do with MDI.</summary>
    public static ICommand? CommandForKey(MDIViewModel mdi, Key key) =>
        Keys.TryGetValue(key, out var select) ? select(mdi) : null;

    private static void OnTargetChanged(Control input, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.OldValue is MDIViewModel)
            input.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);

        if (args.NewValue is MDIViewModel)
            input.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control input || e.Handled || e.KeyModifiers != KeyModifiers.None)
            return;

        if (GetTarget(input) is { } mdi && CommandForKey(mdi, e.Key) is { } command)
        {
            e.Handled = true;
            command.Execute(null);
            MoveCaretToEnd(input);
        }
    }

    /// <summary>Recalling or completing replaces the whole text, so the caret belongs at its end.</summary>
    private static void MoveCaretToEnd(Control input)
    {
        if (input is TextBox box)
            box.CaretIndex = box.Text?.Length ?? 0;
    }
}
