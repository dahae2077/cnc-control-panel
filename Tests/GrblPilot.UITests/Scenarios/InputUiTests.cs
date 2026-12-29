/*
 * InputUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the jog panel and the MDI box really drive a controller — over a real socket,
 * with the commands the operator would send.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;
using System.Windows.Input;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Jog;
using GrblPilot.App.Controls;
using GrblPilot.App.Features.Jog;
using GrblPilot.App.Features.Mdi;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The two input surfaces that move a machine, driven the way the operator drives them.
/// </summary>
/// <remarks>
/// A hold cannot be synthesised: WPF controls read the device's button state, so a raised mouse event
/// neither presses nor clicks and activates the window (measured).
/// <see cref="JogButton"/> therefore exposes <c>Press()</c>/<c>Release()</c>, which run
/// exactly what the mouse handlers run, and the result is checked at the controller: one <c>$J=</c>
/// line, the machine in <c>Jog</c>, and a <c>JOG_CANCEL</c> when the button comes up.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class InputUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void HoldingAContinuousJog_KeepsTheMachineMovingUntilRelease() =>
        RunScenario("jog-continuous-hold", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            session.Main.Jog.JogStepIndex = 0;      // continuous
            session.Ui.Pump();

            UiViewHost.OnInactiveWindow(session, new JogView(), session.Main.Jog, ui =>
            {
                var plus = ui.Require<JogButton>("jog.button.x.plus");
                plus.IsEnabled.Should().BeTrue("a connected controller makes the jog step usable");

                plus.Press();

                WaitForJogLines(session, 1);
                SentJogLines(session).Should().ContainSingle(
                    "holding must not queue more moves — one continuous jog, ended by the cancel");

                session.Ui.WaitFor(() => session.Status.State == ControllerStatus.Jog,
                    TimeSpan.FromSeconds(5)).Should().BeTrue(
                    "the machine must keep moving while the button is held\n" + session.DumpState());
                session.Main.Jog.IsJogging.Should().BeTrue("the jog is still running");

                plus.Release();
            });

            session.Ui.WaitFor(() => session.Status.State != ControllerStatus.Jog,
                TimeSpan.FromSeconds(5)).Should().BeTrue(
                "releasing the button must stop the jog\n" + session.DumpState());
            session.Log.Lines.Should().Contain(line => line.Contains("JOG_CANCEL"),
                "letting go sends the realtime jog cancel");
            session.Main.Jog.IsJogging.Should().BeFalse();

            session.Ui.Capture(artifacts.ScreenPath);
            Output.WriteLine($"continuous jog: {SentJogLines(session).Count} jog line(s) sent");
        });

    [Fact]
    public void AStepJog_MovesOnceAndLeavesTheMachineIdle() =>
        RunScenario("jog-step-once", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            session.Main.Jog.JogStepIndex = 4;      // 1 mm, so the move is visible in the DRO
            session.Ui.Pump();
            double before = session.Status.MposX;

            UiViewHost.OnInactiveWindow(session, new JogView(), session.Main.Jog, ui =>
            {
                var plus = ui.Require<JogButton>("jog.button.x.plus");
                plus.Press();
                plus.Release();
            });

            WaitForJogLines(session, 1);
            SentJogLines(session).Should().ContainSingle();
            SentJogLines(session)[0].Should().Contain("X1.000",
                "the typed step is what the controller is told to move");

            session.Ui.WaitFor(() => Math.Abs(session.Status.MposX - (before + 1.0)) < 0.05,
                TimeSpan.FromSeconds(5)).Should().BeTrue(
                $"the DRO must follow the move (x was {before:F3}, now {session.Status.MposX:F3})");
        });

    [Fact]
    public void SendingFromTheMdiBox_MovesTheMachine() =>
        RunScenario("mdi-send", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            UiViewHost.OnInactiveWindow(session, new MDIView(), session.Main.MDI, ui =>
            {
                // Typed into the box and sent through the box's own Send button — the operator's path.
                ui.SetValue("mdi.box.command", "G0 X2");
                ui.Invoke("mdi.button.send");

                session.Ui.WaitFor(() => session.Status.MposX > 1.5, TimeSpan.FromSeconds(5)).Should()
                    .BeTrue($"the MDI command must reach the controller\n{session.DumpState()}");

                ui.Text("mdi.box.command").Should().NotBe("G0 X2",
                    "the box clears once the command is sent");
            });

            SentLines(session, "G0 X2").Should().NotBeEmpty(
                "the sent command appears in the protocol log");
        });

    [Fact]
    public void TheStepSelector_DecidesWhatTheJogMoves() =>
        RunScenario("jog-step-selector", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            session.Main.Jog.IsCenterUsable.Should().BeTrue("the link is open");
            session.Ui.Require<Button>("jog.button.center").IsEnabled.Should().BeTrue(
                "the center press is live while a link can carry it");

            // The list itself: continuous first, a typed step last — the contract the panel and the
            // protocol both depend on.
            session.Main.Jog.JogStepIndex = JogViewModel.ContinuousIndex;
            session.Ui.Pump();
            session.Main.Jog.IsContinuous.Should().BeTrue("the first entry is continuous jogging");
            session.Main.Jog.CurrentStepDistance.Should().Be(0.0);

            session.Main.Jog.JogStepIndex = 5;
            session.Ui.Pump();
            session.Main.Jog.IsContinuous.Should().BeFalse();
            session.Main.Jog.CurrentStepDistance.Should().Be(10.0, "the fifth entry is a 10 mm step");

            // The typed step: what the operator types is exactly what the controller is told to move.
            session.Main.Jog.JogStepIndex = JogViewModel.CustomStepIndex;
            session.Ui.Pump();
            session.Main.Jog.IsCustomStep.Should().BeTrue("the last entry takes a typed step");

            UiViewHost.OnInactiveWindow(session, new JogView(), session.Main.Jog, ui =>
            {
                ui.SetValue("jog.box.customStep", "0.25");

                var plus = ui.Require<JogButton>("jog.button.x.plus");
                plus.Press();
                plus.Release();
            });

            WaitForJogLines(session, 1);
            SentJogLines(session).Should().ContainSingle().Which.Should().Contain("X0.250",
                "the typed step is sent as written");
        });

    [Fact]
    public void TheMdiBox_AutoSpacesAndHighlightsSyntax() =>
        RunScenario("mdi-syntax-autospace", (session, _) =>
        {
            UiViewHost.OnInactiveWindow(session, new MDIView(), session.Main.MDI, ui =>
            {
                ui.SetValue("mdi.box.command", "G0X10Y-2.5F500");

                ui.Require<TextBox>("mdi.box.command").Text.Should().Be("G0 X10 Y-2.5 F500",
                    "jammed GCode words are separated by single spaces");

                var overlay = ui.Require<TextBlock>("mdi.text.syntaxOverlay");
                string rendered = string.Concat(overlay.Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
                rendered.Should().Be("G0 X10 Y-2.5 F500",
                    "the syntax overlay mirrors the exact text of the MDI box");
                overlay.Inlines.Count.Should().BeGreaterThan(5,
                    "each GCode token is emitted as its own highlighted run");
            });
        });

    [Fact]
    public void TheMdiBox_RecallsTheLastCommandAndCompletesIt() =>
        RunScenario("mdi-history", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            UiViewHost.OnInactiveWindow(session, new MDIView(), session.Main.MDI, ui =>
            {
                ui.SetValue("mdi.box.command", "G4 P0");
                ui.Invoke("mdi.button.send");

                session.Ui.WaitFor(
                        () => session.Main.MDI.ResponseHistory.Any(entry => entry.Contains("> G4 P0")),
                        TimeSpan.FromSeconds(5))
                    .Should().BeTrue("the command and its response must appear in the MDI history\n" +
                                     session.DumpState());

                // Up brings the command back into the box. The key is mapped to the command by the
                // control (MdiInput), and that mapping is what is asserted — the caret/line rule that
                // decides *when* the key applies needs a focused box with a real caret, which the
                // harness deliberately never takes, so pressing the key here would be flaky.
                ICommand? recall = MdiInput.CommandForKey(session.Main.MDI, Key.Up);
                recall.Should().NotBeNull("Up is wired to a command (MdiInput.CommandForKey)");
                recall!.Execute(null);
                session.Main.MDI.MdiText.Should().Be("G4 P0", "the sent command is the history");

                // …and Tab completes a prefix of it.
                session.Main.MDI.MdiText = "G4 P";
                ICommand? complete = MdiInput.CommandForKey(session.Main.MDI, Key.Tab);
                complete.Should().NotBeNull("Tab is wired to a command");
                complete!.Execute(null);
                session.Main.MDI.MdiText.Should().Be("G4 P0", "Tab accepts the suggestion");
            });
        });

    // ── Observing what the controller received ─────────────────────────────

    /// <summary>Lines the controller received that are jog commands.</summary>
    private static List<string> SentJogLines(UiSession session) => SentLines(session, "$J=");

    /// <summary>Lines the controller received that contain <paramref name="needle"/>.</summary>
    private static List<string> SentLines(UiSession session, string needle) =>
        session.Log.Lines.Where(line => line.Contains(needle)).ToList();

    private static void WaitForJogLines(UiSession session, int count) =>
        session.Ui.WaitFor(() => SentJogLines(session).Count >= count, TimeSpan.FromSeconds(5))
            .Should().BeTrue("the jog line must reach the controller\n" + session.DumpState());
}
