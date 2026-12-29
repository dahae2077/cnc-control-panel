/*
 * JogButton.cs - part of ioSender App (WPF)
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace GrblPilot.App.Controls;

/// <summary>
/// A jog button that tells press from release and routes each to a command. Holding a continuous jog
/// has to keep the machine moving until the button comes up, and <see cref="ButtonBase.Click"/> only
/// fires once — on release — so it cannot express the pair.
/// <para>
/// Only the input is handled here: whether a jog is continuous or a fixed step, and what happens on
/// release, are the ViewModel's rules.
/// </para>
/// </summary>
public class JogButton : Button
{
    /// <summary>Command run when the button goes down (start the jog).</summary>
    public static readonly DependencyProperty PressCommandProperty =
        DependencyProperty.Register(nameof(PressCommand), typeof(ICommand), typeof(JogButton),
            new PropertyMetadata(null));

    /// <summary>Command run when the button comes up (stop a continuous jog).</summary>
    public static readonly DependencyProperty ReleaseCommandProperty =
        DependencyProperty.Register(nameof(ReleaseCommand), typeof(ICommand), typeof(JogButton),
            new PropertyMetadata(null));

    private bool _isDown;

    static JogButton()
    {
        // Render as a themed Button. Without this a derived control is styled as an unknown type and
        // falls back to a bare, text-sized box instead of a button (the WPF counterpart of Avalonia's
        // StyleKeyOverride).
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(JogButton), new FrameworkPropertyMetadata(typeof(Button)));
    }

    public JogButton()
    {
        // Never take focus: the arrow keys stay with the window so keyboard jogging keeps working
        // while the mouse is on the panel.
        Focusable = false;
        IsEnabledChanged += (_, e) =>
        {
            if (e.NewValue is false)
                Release();
        };
    }

    /// <summary>Command run when the button goes down.</summary>
    public ICommand? PressCommand
    {
        get => (ICommand?)GetValue(PressCommandProperty);
        set => SetValue(PressCommandProperty, value);
    }

    /// <summary>Command run when the button comes up.</summary>
    public ICommand? ReleaseCommand
    {
        get => (ICommand?)GetValue(ReleaseCommandProperty);
        set => SetValue(ReleaseCommandProperty, value);
    }

    /// <summary>
    /// Starts the jog exactly as a mouse press does. Public because a hold cannot be synthesised:
    /// WPF controls read the <i>device's</i> button state, so a raised mouse event neither presses nor
    /// clicks and even activates the window (measured). The UI
    /// tests drive a hold through this method and check what the controller received.
    /// </summary>
    public void Press()
    {
        if (_isDown)
            return;

        _isDown = true;
        Run(PressCommand);
    }

    /// <summary>Ends the jog exactly as a mouse release does. See <see cref="Press"/>.</summary>
    public void Release()
    {
        if (!_isDown)
            return;

        _isDown = false;
        Run(ReleaseCommand);
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Press();
    }

    /// <inheritdoc />
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Release();
    }

    /// <summary>
    /// Losing the mouse (window deactivated, pointer dragged away) counts as a release — a jog must
    /// never be left running because the button stopped reporting.
    /// </summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        Release();
    }

    private static void Run(ICommand? command)
    {
        if (command?.CanExecute(null) == true)
            command.Execute(null);
    }
}
