/*
 * CommitSlider.cs - part of ioSender App (WPF)
 *
 * A slider that reports the value it ended up on instead of every step along the way.
 *
 * v0.01 / 2026-10-06 / Io Engineering (Terje Io)
 */

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GrblPilot.Wpf.App.Controls;

/// <summary>
/// A <see cref="Slider"/> whose value is handed over when the operator is done with it: on the drop
/// at the end of a drag, after a click on the track, and after the arrow / page keys.
/// </summary>
/// <remarks>
/// The value itself still follows every step (the bound source updates as the thumb moves, so the
/// readout beside the slider tracks the drag). What waits for the drop is <see cref="CommitCommand"/>.
/// That matters where a step is expensive or stateful: the spindle speed slider sends an <c>S</c> word
/// per commit, and one line per pixel of travel would flood the link with speeds the operator is only
/// passing through.
/// <para>
/// The press is tracked rather than the drag itself: a click anywhere on the control (thumb or track)
/// presses it, and the release — or losing the capture, when the pointer is let go outside — is what
/// counts as "done". A single release therefore commits once even though the drop ends capture.
/// </para>
/// </remarks>
public class CommitSlider : Slider
{
    /// <summary>Runs once per finished interaction: drag drop, track click, or key press.</summary>
    public static readonly DependencyProperty CommitCommandProperty =
        DependencyProperty.Register(nameof(CommitCommand), typeof(ICommand), typeof(CommitSlider),
            new PropertyMetadata(null));

    private bool _pressed;

    /// <summary>Hand the value over. Executed with no parameter.</summary>
    public ICommand? CommitCommand
    {
        get => (ICommand?)GetValue(CommitCommandProperty);
        set => SetValue(CommitCommandProperty, value);
    }

    /// <summary>
    /// Report the value the slider is on now. The operator's own gestures call this; a test drives it
    /// the way it drives <c>JogButton.Press/Release</c>, because a synthetic drag would need mouse
    /// input, which the UI scenarios must not inject.
    /// </summary>
    public void Commit() => CommitCommand?.Execute(null);

    /// <inheritdoc />
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _pressed = true;
        base.OnPreviewMouseLeftButtonDown(e);
    }

    /// <inheritdoc />
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);

        if (_pressed)
        {
            _pressed = false;
            Commit();
        }
    }

    /// <inheritdoc />
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);

        // Let go outside the control: the drop still ended the interaction. (_pressed is what keeps
        // this and the mouse-up above from reporting the same release twice.)
        if (_pressed)
        {
            _pressed = false;
            Commit();
        }
    }

    /// <inheritdoc />
    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);

        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down
            or Key.PageUp or Key.PageDown or Key.Home or Key.End)
        {
            Commit();
        }
    }
}
