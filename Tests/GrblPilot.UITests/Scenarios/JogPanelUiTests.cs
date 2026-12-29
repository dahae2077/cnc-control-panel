/*
 * JogPanelUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the jog panel owns the keyboard only while it has focus, says so on its frame, and
 * answers the arrow keys / Page Up / Page Down with the same commands its buttons run.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GrblPilot.App.Controls;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The jog panel's keyboard contract: a press inside it arms the jog keys, the frame's blue border
/// reports that state, and a control that needs the keys itself (the feed box) keeps them.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class JogPanelUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>
    /// The jog panel says when it owns the keyboard: its frame turns accent blue the moment the panel
    /// takes focus — that is when the arrow keys and Page Up / Page Down jog — and goes back to grey as
    /// soon as a control inside takes the keys for itself (the feed box needs them to edit). Without
    /// the highlight the operator cannot tell whether the keys would move the machine.
    /// </summary>
    [Fact]
    public void TheJogFrame_HighlightsWhileThePanelOwnsTheKeyboard() =>
        RunScenario("jog-focus-frame", (session, artifacts) =>
        {
            Control panel = session.Ui.Require<Control>("jog.view");
            var frame = (Border)panel.FindName("JogFrame")!;
            TextBox feed = session.Ui.Require<TextBox>("jog.box.feed");

            Color Brush() => ((SolidColorBrush)frame.BorderBrush).Color;
            Color idle = Brush();

            // A press in the panel's empty padding must land on the panel. Without a Background the
            // frame is not hit-testable, so the press falls through to the page behind it and the
            // panel never takes the keyboard — the operator has to press a control first.
            Point blank = new(5d, 5d);
            HitTestResult? hit = VisualTreeHelper.HitTest(panel, blank);
            hit.Should().NotBeNull("the panel's empty area must be clickable");
            IsInside(hit!.VisualHit, panel).Should().BeTrue("the press must land in the jog panel");

            session.Ui.Capture(Path.Combine(artifacts.Root, "jog-idle.png"));

            panel.Focus();
            session.Ui.Pump();

            panel.IsKeyboardFocused.Should().BeTrue("focus is what arms the jog keys");
            Brush().Should().Be(Color.FromRgb(0x3E, 0x9B, 0xFF),
                "the frame must show that the arrow keys would jog");
            session.Ui.CaptureElement("jog.view", Path.Combine(artifacts.Root, "jog-focused.png"));
            session.Ui.Capture(artifacts.ScreenPath);

            feed.Focus();
            session.Ui.Pump();

            panel.IsKeyboardFocused.Should().BeFalse("the box needs the keys for its caret");
            Brush().Should().Be(idle, "no highlight while the keys would not jog");

            // A press on a jog button — which never takes focus itself — hands the panel the keys, so
            // tapping the pad arms keyboard jogging and lights the frame.
            JogButton jogButton = session.Ui.Require<JogButton>("jog.button.x.plus");
            JogPanelInput.TakeKeyboardFocus(panel, jogButton);
            session.Ui.Pump();

            panel.IsKeyboardFocused.Should().BeTrue("tapping a jog button arms the arrow keys");
            Brush().Should().Be(Color.FromRgb(0x3E, 0x9B, 0xFF));

            // A press in the feed box leaves the keys with the box: editing must never jog.
            feed.Focus();
            session.Ui.Pump();
            JogPanelInput.TakeKeyboardFocus(panel, feed);
            session.Ui.Pump();

            panel.IsKeyboardFocused.Should().BeFalse("a press in the box keeps the keys in the box");
            Brush().Should().Be(idle);

            // A press on a step ComboBox item (which lives in a separate Popup visual tree) must
            // not steal focus back to the panel — doing so closes the dropdown and cancels selection.
            ComboBox stepCombo = session.Ui.Require<ComboBox>("jog.combo.step");
            stepCombo.Focus();
            stepCombo.IsDropDownOpen = true;
            session.Ui.Pump();
            var item = (ComboBoxItem)stepCombo.Items[3]; // 0.1
            JogPanelInput.TakeKeyboardFocus(panel, item);
            session.Ui.Pump();

            panel.IsKeyboardFocused.Should().BeFalse("a press inside the step dropdown must not steal focus");
            stepCombo.IsDropDownOpen.Should().BeTrue("the dropdown must stay open long enough to pick an item");
            stepCombo.IsDropDownOpen = false;
            session.Ui.Pump();

            // An empty-space press (the frame's padding) arms the keys too: the operator clicks the
            // pad's background, not necessarily one of its controls.
            JogPanelInput.TakeKeyboardFocus(panel, hit.VisualHit as DependencyObject);
            session.Ui.Pump();

            panel.IsKeyboardFocused.Should().BeTrue("a press on the panel's own background focuses it");
            Brush().Should().Be(Color.FromRgb(0x3E, 0x9B, 0xFF));

            // The keys the frame promises: press starts, release stops — the JogButtons' contract.
            var jog = session.Main.Jog;
            JogPanelInput.CommandForKey(jog, Key.Left).Should().BeSameAs(jog.JogXMinusCommand);
            JogPanelInput.CommandForKey(jog, Key.Right).Should().BeSameAs(jog.JogXPlusCommand);
            JogPanelInput.CommandForKey(jog, Key.Up).Should().BeSameAs(jog.JogYPlusCommand);
            JogPanelInput.CommandForKey(jog, Key.Down).Should().BeSameAs(jog.JogYMinusCommand);
            JogPanelInput.CommandForKey(jog, Key.PageUp).Should().BeSameAs(jog.JogZPlusCommand);
            JogPanelInput.CommandForKey(jog, Key.PageDown).Should().BeSameAs(jog.JogZMinusCommand);
        });

    /// <summary>True when <paramref name="element"/> is <paramref name="ancestor"/> or below it.</summary>
    private static bool IsInside(DependencyObject? element, DependencyObject ancestor)
    {
        for (; element is not null; element = VisualTreeHelper.GetParent(element))
        {
            if (ReferenceEquals(element, ancestor))
                return true;
        }

        return false;
    }
}
