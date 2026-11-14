/*
 * ProbingUiTests.cs - part of GrblPilot UI tests
 *
 * Probing down the real path: an in-process GrblPilot.Simulator on a real socket, driven by the app's own
 * probing panel, asserting what the operator is left looking at.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Windows.Controls;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Probing;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The probe, from the panel's press to the work zero it leaves behind.
/// </summary>
[Collection(UiCollection.Name)]
public sealed class ProbingUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>Where the machine stands before a downward probe — a real machine works below its home.</summary>
    private const double StartZ = 50;

    /// <summary>Where the probe's surface is, in machine coordinates: 5 mm below the start.</summary>
    private const double SurfaceZ = 45;

    /// <summary>The offset the operator types for a touch plate of that thickness.</summary>
    private const double PlateThickness = 10;

    [Fact]
    public void AProbeTouchesTheSurface_AndItsPointBecomesTheWorkZero() =>
        RunScenario("probing-touch-off", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log, config => config.ProbeSurfaceZ = SurfaceZ);
            Connect(session, simulator);
            MoveAboveTheSurface(session);

            ProbingViewModel probing = session.Main.Probing;
            probing.SelectDirectionCommand.Execute("-Z");
            probing.FeedRate = 2000;      // a bench probe: the assertions are about the result, not the feed
            probing.MaxDistance = 10;
            probing.ProbeOffset = PlateThickness;

            // The panel is a modal (the jog panel's button opens it), so the operator's view of the
            // result is the dialog's.
            session.OpenProbing(ui =>
            {
                probing.StartProbeCommand.Execute(null);

                session.Ui.WaitFor(() => probing.IsSuccess, TimeSpan.FromSeconds(15))
                    .Should().BeTrue($"the probe must touch the surface and say so\n{session.DumpState()}");

                // ① The panel says where it touched — the rendered text, not just the view model.
                TextBlock result = ui.Require<TextBlock>("probing.text.result");
                result.Text.Should().Be(probing.ResultText);
                result.IsVisible.Should().BeTrue($"the result must be on screen\n{session.DumpState()}");
                result.Text.Should().Contain("45.000",
                    "the probe stopped on the surface, not at the end of its 10 mm travel");

                // A modal window is not drawn by a RenderTargetBitmap, so the panel is what is captured.
                ui.CaptureElement("probing.view", artifacts.ScreenPath);

                // ② The zero is only offered now, and pressing it really writes it: the controller's own status
                //    report brings Z back reading the plate's thickness.
                Button zero = ui.Require<Button>("probing.button.setZero");

                zero.IsEnabled.Should().BeTrue(
                    $"a probe that touched can be turned into a work zero " +
                    $"(vm: canSetZero={probing.CanSetZero}, success={probing.IsSuccess}, " +
                    $"canExecute={probing.SetZeroCommand.CanExecute(null)}, " +
                    $"bound={ReferenceEquals(zero.DataContext, probing)}, command={zero.Command is not null})");

                probing.SetZeroCommand.Execute(null);

                session.Ui.WaitFor(() => Math.Abs(session.Main.Status.PosZ - PlateThickness) < 0.001,
                        TimeSpan.FromSeconds(5))
                    .Should().BeTrue($"the probed point must read as the plate's thickness\n{session.DumpState()}");

                session.Ui.Text("dro.text.z").Should().Be("10.000", "the DRO draws the new work zero");

                Output.WriteLine($"probe result: {result.Text}");
            }).Should().NotBeNull("the probing dialog must open");
        });

    [Fact]
    public void AProbeThatNeverTouches_SaysSoAndSetsNoZero() =>
        RunScenario("probing-no-contact", (session, artifacts) =>
        {
            // The surface is beyond the end of the commanded travel: the probe runs out of distance.
            using var simulator = new SimulatorFixture(session.Log, config => config.ProbeSurfaceZ = 20);
            Connect(session, simulator);
            MoveAboveTheSurface(session);

            ProbingViewModel probing = session.Main.Probing;
            probing.SelectDirectionCommand.Execute("-Z");
            probing.FeedRate = 2000;
            probing.MaxDistance = 10;

            session.OpenProbing(ui =>
            {
                probing.StartProbeCommand.Execute(null);

                session.Ui.WaitFor(() => !probing.IsProbing && probing.HasResult && !probing.IsSuccess,
                        TimeSpan.FromSeconds(15))
                    .Should().BeTrue($"a probe that finds nothing must say so\n{session.DumpState()}");

                TextBlock result = ui.Require<TextBlock>("probing.text.result");
                result.IsVisible.Should().BeTrue();
                result.Text.Should().Be(probing.ResultText);

                ui.CaptureElement("probing.view", artifacts.ScreenPath);

                // There is nothing to set a zero from, and the controller is locked out the way grbl locks out
                // a failed probe (ALARM:5) — the operator has to unlock it before anything else will run.
                ui.Require<Button>("probing.button.setZero").IsEnabled.Should().BeFalse();
                session.Ui.WaitFor(() => session.Main.Status.State == ControllerStatus.Alarm,
                        TimeSpan.FromSeconds(5))
                    .Should().BeTrue($"a failed probe is an alarm on the controller\n{session.DumpState()}");

                Output.WriteLine($"probe result: {result.Text}");
            }).Should().NotBeNull("the probing dialog must open");
        });

    /// <summary>
    /// The dialog carries the jog panel: a modal blocks the shell's own keypad, and positioning the
    /// head before a probe is the same setup step — closing and reopening the dialog between probes is
    /// what the field flow cannot afford.
    /// </summary>
    [Fact]
    public void TheProbingDialog_CarriesTheJogPanel() =>
        RunScenario("probing-jog-panel", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            Connect(session, simulator);

            session.OpenProbing(ui =>
            {
                // The keys are the dialog's own — the shell's copy is behind the modal.
                foreach (string id in new[] { "jog.button.x.minus", "jog.button.x.plus",
                                              "jog.button.y.minus", "jog.button.y.plus",
                                              "jog.button.z.minus", "jog.button.z.plus",
                                              "jog.button.center", "jog.combo.step", "jog.box.feed" })
                {
                    ui.IsVisibleAndSized(id).Should().BeTrue(
                        $"'{id}' must be on screen in the probing dialog\n{session.DumpState()}");
                }

                // The panel's own way into probing is left out here: pressing it would open a second
                // dialog on top of the one it was pressed in.
                ui.Require<Button>("jog.button.probing").IsVisible.Should().BeFalse();

                // A key really moves the head: the 1.0 mm step is the selector's fifth entry
                // (continuous first, then the presets in JogViewModel.JogSteps order).
                session.Main.Jog.JogStepIndex = 4;

                ui.Require<Button>("jog.button.x.plus").IsEnabled.Should().BeTrue(
                    $"the jog key must be live while the dialog is up\n{session.DumpState()}");

                session.Main.Jog.JogXPlusCommand.Execute(null);

                session.Ui.WaitFor(() => Math.Abs(session.Main.Status.MposX - 1.0) < 0.01,
                        TimeSpan.FromSeconds(10))
                    .Should().BeTrue($"the jog key must move the machine one step\n{session.DumpState()}");

                // A modal window is not drawn by a RenderTargetBitmap and the dialog has no background
                // of its own, so what comes back is the panels over transparency — the artifact is the
                // two columns side by side, which is the claim.
                ui.Capture(artifacts.ScreenPath);
                Output.WriteLine($"X after one jog: {session.Main.Status.MposX:F3}");
            }).Should().NotBeNull("the jog panel's probing button must open the dialog");
        });

    /// <summary>
    /// Stands the machine where a downward probe has somewhere to go. A real machine homes to the top of
    /// its travel and works below it; the simulator starts at its origin, which is the bottom, so a
    /// <c>-Z</c> probe from there would have nowhere to move.
    /// </summary>
    private static void MoveAboveTheSurface(UiSession session)
    {
        session.Main.MDI.MdiText = $"G90 G0 Z{StartZ}";

        // Not awaited: the continuation needs the UI thread this scenario is running on (the harness
        // pumps the dispatcher while it waits).
        _ = session.Main.MDI.SendMDICommand.ExecuteAsync(null);

        session.Ui.WaitFor(() => Math.Abs(session.Main.Status.MposZ - StartZ) < 0.1, TimeSpan.FromSeconds(10))
            .Should().BeTrue($"the machine must stand above the surface before it is probed\n" +
                             session.DumpState());
    }
}
