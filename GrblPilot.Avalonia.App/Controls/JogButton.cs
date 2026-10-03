/*
 * JogButton.cs - part of ioSender App (Avalonia)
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

namespace GrblPilot.Avalonia.App.Controls;

/// <summary>
/// A jog button that tells press from release and routes each to a command. Holding a
/// continuous jog has to keep the machine moving until the button comes up, and
/// <see cref="Button.Click"/> only fires once — on release — so it cannot express the pair.
/// <para>
/// Only the input is handled here: whether a jog is continuous or a fixed step, and what
/// happens on release, are the ViewModel's rules.
/// </para>
/// </summary>
public class JogButton : Button
{
    /// <summary>Command run when the button goes down (start the jog).</summary>
    public static readonly StyledProperty<ICommand?> PressCommandProperty =
        AvaloniaProperty.Register<JogButton, ICommand?>(nameof(PressCommand));

    /// <summary>Command run when the button comes up (stop a continuous jog).</summary>
    public static readonly StyledProperty<ICommand?> ReleaseCommandProperty =
        AvaloniaProperty.Register<JogButton, ICommand?>(nameof(ReleaseCommand));

    private bool _isDown;

    public JogButton()
    {
        // Never take focus: the arrow keys stay with the window so keyboard jogging keeps
        // working while the mouse is on the panel.
        Focusable = false;
    }

    /// <summary>
    /// Render as a themed button. A derived control is otherwise styled as an unknown type and
    /// falls back to a bare, text-sized box instead of a button.
    /// </summary>
    protected override Type StyleKeyOverride => typeof(Button);

    public ICommand? PressCommand
    {
        get => GetValue(PressCommandProperty);
        set => SetValue(PressCommandProperty, value);
    }

    public ICommand? ReleaseCommand
    {
        get => GetValue(ReleaseCommandProperty);
        set => SetValue(ReleaseCommandProperty, value);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _isDown = true;
            Run(PressCommand);
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        Release();
    }

    /// <summary>
    /// Losing the pointer (window deactivated, pointer dragged away) counts as a release —
    /// a jog must never be left running because the button stopped reporting.
    /// </summary>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Release();
    }

    private void Release()
    {
        if (!_isDown)
            return;

        _isDown = false;
        Run(ReleaseCommand);
    }

    private static void Run(ICommand? command)
    {
        if (command?.CanExecute(null) == true)
            command.Execute(null);
    }
}
