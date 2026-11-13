/*
 * RealMachineUiSmokeTests.cs - part of GrblPilot UI tests
 *
 * Contract: the application the operator actually uses — connection dialog, DRO, jog panel — talks
 * to the one physical grblHAL controller. Nothing here starts a program; each axis takes one 1 mm
 * step and comes straight back.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;
using System.Text.RegularExpressions;
using GrblPilot.App.Controls;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Jog;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The app-side end-to-end smoke against <see cref="RealMachineEndpoint"/>: connect through the
/// operator's own dialog, read the DRO, jog each axis one millimetre and back, then leave the link.
/// </summary>
/// <remarks>
/// The rest of the real-hardware suites call <c>RealMachineSession</c> or the streaming assembly
/// directly. This is the only test that goes through the app's own wiring — <c>ConnectionViewModel</c>
/// → <c>CommunicationService</c> → <c>GrblProtocol</c> → <c>StatusViewModel</c> → the views — which is
/// what the operator's connection→DRO→jog path really is.
/// <para>
/// It moves the machine, so it is gated: without <c>GRBLPILOT_REAL_MACHINE=1</c> it is skipped. Run it
/// with no stock or tool fitted, with the operator at the emergency stop, as
/// <c>agent/specs/real-machine.md</c> requires.
/// </para>
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class RealMachineUiSmokeTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>Distance each axis travels before it comes back, in mm.</summary>
    private const double TravelMm = 1.0;

    /// <summary>
    /// Step selector index of <see cref="TravelMm"/>. The selector is one-based with continuous jog
    /// first, so the index is the preset's position plus one.
    /// </summary>
    private static readonly int OneMillimetreStepIndex =
        Array.IndexOf(JogViewModel.JogSteps, TravelMm) + 1;

    /// <summary>How far off the commanded position the controller may report, in mm.</summary>
    private const double ToleranceMm = 0.05;

    /// <summary>Time the controller gets for a connection or a one-millimetre move.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    [RealMachineFact]
    public void TheApp_ConnectsJogsEachAxisAndLeavesTheController() =>
        RunScenario("real-machine-app-smoke", (session, artifacts) =>
        {
            ConnectToTheMachine(session);
            SelectTheMachineTab(session);

            // The DRO is the panel the operator reads: it must show what the controller reported, not
            // an empty shell. The work position is the one every jog below moves.
            session.Ui.IsVisibleAndSized("dro.text.x").Should().BeTrue("the DRO must be on screen");
            session.Ui.Text("status.text.state").Should().Be("Idle",
                "the state the controller reported must reach the rendered status bar");

            session.Main.Jog.JogStepIndex = OneMillimetreStepIndex;
            session.Main.Jog.JogFeedRate = 300;
            session.Ui.Pump();

            session.Main.Jog.IsContinuous.Should().BeFalse("this run must send fixed steps, not a held jog");
            session.Main.Jog.CurrentStepDistance.Should().Be(TravelMm);
            Output.WriteLine($"connected: {RealMachineEndpoint.ConnectionString}, " +
                             $"state='{session.Ui.Text("status.text.state")}', " +
                             $"Mpos=({session.Main.Status.MposX:F3}, {session.Main.Status.MposY:F3}, " +
                             $"{session.Main.Status.MposZ:F3})");

            JogOneAxis(session, "X", () => session.Main.Status.MposX,
                       "jog.button.x.plus", "jog.button.x.minus");
            JogOneAxis(session, "Y", () => session.Main.Status.MposY,
                       "jog.button.y.plus", "jog.button.y.minus");
            JogOneAxis(session, "Z", () => session.Main.Status.MposZ,
                       "jog.button.z.plus", "jog.button.z.minus");

            // The rendered DRO follows the report the jog produced — VM value and view text together.
            AssertDroFollows(session, "dro.text.mpos.x", session.Main.Status.MposX);
            AssertDroFollows(session, "dro.text.mpos.y", session.Main.Status.MposY);
            AssertDroFollows(session, "dro.text.mpos.z", session.Main.Status.MposZ);

            session.Ui.Text("status.text.state").Should().Be("Idle", "the jog must leave the controller idle");
            session.Main.Job.State.Should().Be(JobState.Idle, "this smoke must not start a program");
            session.Ui.Capture(artifacts.ScreenPath);

            session.Main.Connection.DisconnectCommand.Execute(null);
            session.Ui.WaitFor(() => !session.Main.Connection.IsConnected, TimeSpan.FromSeconds(10))
                .Should().BeTrue("the operator's own Disconnect must close the link");
            Output.WriteLine("link closed; the machine is back where the run found it");
        });

    /// <summary>
    /// Aims the operator's connection dialog at <see cref="RealMachineEndpoint"/> and presses its own
    /// Connect button, then waits for the link and for an Idle report.
    /// </summary>
    private static void ConnectToTheMachine(UiSession session)
    {
        // Stream type first: changing it rewrites the connection string to the default host.
        session.Main.Connection.StreamType = StreamType.Tcp;
        session.Main.Connection.ConnectionString = RealMachineEndpoint.ConnectionString;
        session.Ui.Pump();

        session.Ui.RunModal(
            () => session.Main.ToolWindows!.OpenConnectionSettingsCommand.Execute(null),
            window => new Ui(window).Invoke("connection.button.connect"));

        session.Ui.WaitFor(() => session.Main.Connection.IsConnected, Patience)
            .Should().BeTrue($"the app must open {RealMachineEndpoint.ConnectionString} " +
                             $"(last error: '{session.Main.Connection.LastError}')");

        session.Ui.WaitFor(() => session.Main.Status.State == ControllerStatus.Idle, Patience)
            .Should().BeTrue("the controller must report Idle — an Alarm or a silent link means the " +
                             "operator has to clear the machine before this run");
    }

    /// <summary>Shows the tab that hosts the DRO and the jog panel.</summary>
    private static void SelectTheMachineTab(UiSession session)
    {
        if (session.Main.MainTabIndex != 0)
            session.Ui.SelectTab("shell.tab.grbl");

        session.Main.MainTabIndex.Should().Be(0, "the DRO and the jog panel live in the Grbl tab");
        session.Ui.Pump();
    }

    /// <summary>
    /// One axis, one step out and one step back, through the panel's own buttons. The travel is read
    /// from the controller's reports — the app's round trip, not a value the test wrote.
    /// </summary>
    private void JogOneAxis(UiSession session, string axis, Func<double> position, string plusId, string minusId)
    {
        double home = position();
        double away = home + TravelMm;

        Press(session, plusId);
        session.Ui.WaitFor(() => Math.Abs(position() - away) <= ToleranceMm, Patience)
            .Should().BeTrue($"{axis}+ must reach {away:F3} mm (reported {position():F3})");

        // One step, not a runaway: a jog that ignores the selected step would show up here.
        Math.Abs(position() - home).Should().BeLessThan(2 * TravelMm,
            $"{axis} must stay inside the selected {TravelMm} mm step");

        Press(session, minusId);
        session.Ui.WaitFor(() => Math.Abs(position() - home) <= ToleranceMm, Patience)
            .Should().BeTrue($"{axis}- must return to {home:F3} mm (reported {position():F3})");

        Output.WriteLine($"{axis}: {home:F3} → {away:F3} → {position():F3} mm");
    }

    /// <summary>
    /// Presses a jog button exactly as the mouse does. A held jog cannot be synthesised (WPF reads the
    /// device's button state), so the control's own <see cref="JogButton.Press"/> is the contract; a
    /// fixed step moves on press and the release stops nothing.
    /// </summary>
    private static void Press(UiSession session, string automationId)
    {
        var button = session.Ui.Require<JogButton>(automationId);
        button.Press();
        button.Release();
        session.Ui.Pump();
    }

    /// <summary>The rendered DRO text must agree with the status the controller reported.</summary>
    private static void AssertDroFollows(UiSession session, string automationId, double expected)
    {
        string text = session.Ui.Text(automationId) ?? string.Empty;
        double shown = Parse(text, automationId);

        shown.Should().BeApproximately(expected, 0.01,
            $"'{automationId}' must show the position the controller reported");
    }

    /// <summary>Parses a DRO readout, which the view formats with the current culture.</summary>
    /// <remarks>
    /// The control's automation name carries its own prefix (<c>"M  0.000"</c> for the machine
    /// position), so only the first number in the text is the value.
    /// </remarks>
    private static double Parse(string text, string automationId)
    {
        Match match = Regex.Match(text, @"[-+]?\d+(?:[.,]\d+)?");

        foreach (CultureInfo culture in new[] { CultureInfo.CurrentCulture, CultureInfo.InvariantCulture })
        {
            if (match.Success && double.TryParse(match.Value, NumberStyles.Float, culture, out double value))
                return value;
        }

        throw new InvalidOperationException($"'{automationId}' did not hold a number: '{text}'");
    }
}
