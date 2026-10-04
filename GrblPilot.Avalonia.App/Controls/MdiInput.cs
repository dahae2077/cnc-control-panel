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
using GrblPilot.UI.Features.Mdi;

namespace GrblPilot.Avalonia.App.Controls;

/// <summary>
/// Gives the MDI box its command line manners: ↑ and ↓ walk back and forward through the commands
/// sent from there, Tab takes the completion hint into the box, and a second Enter — on the empty
/// line the first one opened — sends what has been typed.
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

    /// <summary>
    /// True when Enter means "send" rather than "new line": the caret sits on an empty line and
    /// there is something to send. The operator types a command, presses Enter to open a new line,
    /// and the second Enter on that empty line sends the lot. An empty box has nothing to send, so
    /// Enter there just opens the line.
    /// </summary>
    public static bool EnterSends(string text, int caretIndex) =>
        !string.IsNullOrWhiteSpace(text) && IsOnAnEmptyLine(text, caretIndex);

    /// <summary>True when the line the caret is on holds nothing at all.</summary>
    public static bool IsOnAnEmptyLine(string text, int caretIndex)
    {
        (int start, int end) = LineAround(text, caretIndex);
        return string.IsNullOrWhiteSpace(text[start..end]);
    }

    /// <summary>True when the caret is on the first line — where ↑ belongs to the history.</summary>
    public static bool IsOnFirstLine(string text, int caretIndex) =>
        !text[..Caret(text, caretIndex)].Contains('\n');

    /// <summary>True when the caret is on the last line — where ↓ belongs to the history.</summary>
    public static bool IsOnLastLine(string text, int caretIndex) =>
        !text[Caret(text, caretIndex)..].Contains('\n');

    private static int Caret(string text, int caretIndex) => Math.Clamp(caretIndex, 0, text.Length);

    /// <summary>The bounds of the line the caret sits on.</summary>
    private static (int Start, int End) LineAround(string text, int caretIndex)
    {
        int caret = Caret(text, caretIndex);
        int start = caret == 0 ? 0 : text.LastIndexOf('\n', caret - 1) + 1;
        int end = text.IndexOf('\n', caret);

        return (start, end < 0 ? text.Length : end);
    }

    private static void OnTargetChanged(Control input, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.OldValue is MDIViewModel)
            input.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);

        if (args.NewValue is MDIViewModel)
            input.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
    }

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox input || e.Handled || e.KeyModifiers != KeyModifiers.None)
            return;

        if (GetTarget(input) is not { } mdi)
            return;

        string text = input.Text ?? string.Empty;

        // A second Enter on the empty line the first one opened is the operator saying "go".
        if (e.Key == Key.Enter && EnterSends(text, input.CaretIndex))
        {
            e.Handled = true;
            mdi.SendMDICommand.Execute(null);
            return;
        }

        // ↑/↓ belong to the caret while a multi-line command is being written: only at the ends of
        // the text do they walk the command history.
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
