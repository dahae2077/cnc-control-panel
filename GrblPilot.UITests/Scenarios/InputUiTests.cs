/*
 * InputUiTests.cs - part of GrblPilot UI tests
 *
 * Phase 3 acceptance: the jog panel and the MDI box really drive a controller — over a real socket,
 * with the commands the operator would send.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Grbl;
using GrblPilot.Wpf.App.Controls;
using GrblPilot.Wpf.App.Features.Jog;
using GrblPilot.Wpf.App.Features.Mdi;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The two input surfaces that move a machine, driven the way the operator drives them.
/// </summary>
/// <remarks>
/// A hold cannot be synthesised: WPF controls read the device's button state, so a raised mouse event
/// neither presses nor clicks and activates the window (measured — docs/wpf-migration-design.md
/// §6.3-3). <see cref="JogButton"/> therefore exposes <c>Press()</c>/<c>Release()</c>, which run
/// exactly what the mouse handlers run, and the result is checked at the controller: one <c>$J=</c>
/// line, the machine in <c>Jog</c>, and a <c>JOG_CANCEL</c> when the button comes up.
/// </remarks>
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

                session.Ui.WaitFor(() => session.Status.GrblState == GrblStates.Jog,
                    TimeSpan.FromSeconds(5)).Should().BeTrue(
                    "the machine must keep moving while the button is held\n" + session.DumpState());
                session.Main.Jog.IsJogging.Should().BeTrue("the jog is still running");

                plus.Release();
            });

            session.Ui.WaitFor(() => session.Status.GrblState != GrblStates.Jog,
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
