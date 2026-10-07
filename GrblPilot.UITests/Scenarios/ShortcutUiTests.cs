/*
 * ShortcutUiTests.cs - part of GrblPilot UI tests
 *
 * The keyboard shortcuts the shell advertises: the Reset button's tip says "Ctrl-X — 소프트 리셋", so
 * pressing Ctrl-X has to send the controller's reset byte. The tip is the operator's only notice that
 * the key exists — a tip with nothing behind it (or worse, one that lets the focused text box cut) is a
 * promise the app does not keep.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;
using System.Windows.Input;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// One shortcut, from the gesture the shell binds to the byte that reaches the controller.
/// </summary>
/// <remarks>
/// No key is injected (the harness never touches the operator's input): the binding's own command is
/// what runs, which is exactly what the gesture would invoke — and what is observed is the controller's
/// side of it, in the simulator's log.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class ShortcutUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void TheAdvertisedResetShortcut_ResetsTheController() =>
        RunScenario("shortcut-ctrl-x-reset", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);

            KeyBinding reset = session.Ui.Window.InputBindings.OfType<KeyBinding>()
                .Single(binding => binding.Modifiers == ModifierKeys.Control && binding.Key == Key.X);

            // The Reset button's tip is the only place the key is announced, so the gesture has to run
            // that button's own command — two commands behind one label would drift apart.
            var button = session.Ui.Require<Button>("grbl.button.reset");
            ReferenceEquals(reset.Command, button.Command).Should().BeTrue(
                "Ctrl-X must run the command the Reset button advertises");

            // With no link the shortcut refuses, exactly as the disabled button does: a soft reset the
            // controller never receives must not look like one that was sent.
            reset.Command!.CanExecute(null).Should().BeFalse(
                "a shortcut for the controller must be gated the way its button is");

            Connect(session, simulator);

            reset.Command!.CanExecute(null).Should().BeTrue($"the link is up\n{session.DumpState()}");

            reset.Command!.Execute(null);        // what pressing Ctrl-X does

            session.Ui.WaitFor(
                    () => session.Log.Lines.Any(line => line.Contains("RESET (0x18)", StringComparison.Ordinal)),
                    TimeSpan.FromSeconds(5))
                .Should().BeTrue($"Ctrl-X must send the reset byte down the link\n{session.DumpState()}");

            session.Ui.Capture(artifacts.ScreenPath);
            Output.WriteLine("Ctrl-X sent 0x18; the simulator logged it");
        });
}
