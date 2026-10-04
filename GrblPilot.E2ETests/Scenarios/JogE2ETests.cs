using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GrblPilot.Avalonia.App.Controls;
using GrblPilot.Avalonia.App.Features.Jog;
using GrblPilot.Core.Grbl;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

using GrblPilot.UI.Features.Jog;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// Jogging is the shortest path from "a command" to "the machine moved": the press command
/// sends <c>$J=</c> over TCP and the DRO follows only because the app polls status.
/// <para>
/// Jogging is a press/release pair. A continuous jog keeps the machine moving until the
/// release, while a fixed step moves exactly once per press however long the button is held.
/// These scenarios run the two commands the panel is wired to and read the controller's own
/// answer, so no keyboard or mouse input is injected. The wiring that turns a real button
/// press or arrow key into those commands is pinned by the headless view tests.
/// </para>
/// </summary>
[Collection(E2ECollection.Name)]
public class JogE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    [AvaloniaFact]
    public void JogXPlus_MovesTheMachine_AndTheDroFollows()
    {
        RunScenario("jog-x-plus-moves-machine", session =>
        {
            Start(session);
            session.Main.Jog.JogStepIndex = 4; // 1 mm, so the move is visible

            double before = session.Status.MposX;
            Press(FindJogButton(session.Window, "X", "+"));

            E2EInput.WaitFor(() => session.Status.MposX > before + 0.5, DefaultTimeout)
                .Should().BeTrue(
                    $"jogging X+ must move the machine (before={before:F3})\n" + session.DumpState());
        });
    }

    /// <summary>
    /// Continuous mode: the press starts a jog that keeps going, and the release stops it. The
    /// controller is asked, not the ViewModel — the state has to be Jog while held and leave
    /// Jog again once the button comes up.
    /// </summary>
    [AvaloniaFact]
    public void HoldingTheButton_JogsContinuously_UntilItIsReleased()
    {
        RunScenario("jog-hold-continuous", session =>
        {
            Start(session);
            SelectContinuous(session);
            var xPlus = FindJogButton(session.Window, "X", "+");

            Press(xPlus);

            E2EInput.WaitFor(() => session.Status.GrblState == GrblStates.Jog, DefaultTimeout)
                .Should().BeTrue(
                    "holding X+ in continuous mode must start a jog\n" + session.DumpState());

            WaitForJogLines(session, 1);
            SentJogLines(session).Should().ContainSingle()
                .Which.Should().Contain("X1000", "a continuous jog is one long move, ended by the cancel");

            // Still moving once the press is over: this is what "continuous" has to mean.
            E2EInput.PumpFor(TimeSpan.FromMilliseconds(700));

            session.Status.GrblState.Should().Be(GrblStates.Jog,
                "the machine must keep moving while the button is held");
            SentJogLines(session).Should().ContainSingle("holding must not queue more moves");
            session.Main.Jog.IsJogging.Should().BeTrue("the jog is still running");

            Release(xPlus);

            E2EInput.WaitFor(() => session.Status.GrblState != GrblStates.Jog, DefaultTimeout)
                .Should().BeTrue("releasing the button must stop the jog\n" + session.DumpState());

            session.Log.Contains("JOG_CANCEL").Should().BeTrue(
                "the release must cancel the jog on the controller, not wait for the distance");
            session.Main.Jog.IsJogging.Should().BeFalse();
        });
    }

    /// <summary>
    /// A fixed step is one move per press. Holding the button must not repeat it — the repeats
    /// a held key produces are covered here — and the release must not cancel the step that
    /// already went out.
    /// </summary>
    [AvaloniaFact]
    public void HoldingTheButton_InStepMode_MovesExactlyOneStep()
    {
        RunScenario("jog-hold-step", session =>
        {
            Start(session);
            SelectStep(session, 4); // 1.0 mm
            var xPlus = FindJogButton(session.Window, "X", "+");
            double before = session.Status.MposX;

            Press(xPlus);
            Press(xPlus); // the button (or a repeating key) is still down
            Press(xPlus);

            WaitForJogLines(session, 1);
            SentJogLines(session).Should().ContainSingle()
                .Which.Should().Contain("X1.000");

            Release(xPlus);
            E2EInput.PumpFor(TimeSpan.FromMilliseconds(300));

            SentJogLines(session).Should().ContainSingle("a held button must still move the machine once");
            session.Log.Contains("JOG_CANCEL").Should().BeFalse(
                "releasing a fixed step must not cut that step short");
            E2EInput.WaitFor(() => Math.Abs(session.Status.MposX - (before + 1.0)) < 0.01, DefaultTimeout)
                .Should().BeTrue(
                    $"the single step must complete (before={before:F3}, now={session.Status.MposX:F3})\n"
                    + session.DumpState());
        });
    }

    /// <summary>
    /// The panel's step selector is what puts jogging into continuous mode: the first entry is
    /// the continuous one. An off-by-one there silently sent the neighbouring distance, and the
    /// last entry sent a zero-length move.
    /// </summary>
    [AvaloniaFact]
    public void StepSelector_MapsToTheStepDistances()
    {
        RunScenario("jog-step-selector", session =>
        {
            Start(session);

            SelectStep(session, JogViewModel.ContinuousIndex);
            session.Main.Jog.IsContinuous.Should().BeTrue("the first entry is continuous jogging");
            session.Main.Jog.CurrentStepDistance.Should().Be(0.0);

            SelectStep(session, 5);
            session.Main.Jog.IsContinuous.Should().BeFalse();
            session.Main.Jog.CurrentStepDistance.Should().Be(10.0, "the fifth entry is a 10 mm step");

            // The typed step: the controller has to receive exactly what was typed in.
            SelectStep(session, JogViewModel.CustomStepIndex);
            session.Main.Jog.IsCustomStep.Should().BeTrue("the last entry takes a typed step");
            session.Main.Jog.CustomStepText = "0.25";

            Press(FindJogButton(session.Window, "X", "+"));

            WaitForJogLines(session, 1);
            SentJogLines(session).Should().ContainSingle().Which.Should().Contain("X0.250");
        });
    }

    // -- Helpers ----------------------------------------

    private static void Start(E2ESession session)
    {
        session.Connect(DefaultTimeout).Should().BeTrue(
            "jogging needs a connection\n" + session.DumpState());
        session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
            "the DRO must be live before jogging\n" + session.DumpState());
    }

    /// <summary>
    /// Runs the command a button press is wired to — the same call the panel makes — so a
    /// scenario covers the ViewModel and the protocol without injecting input events.
    /// </summary>
    private static void Press(JogButton button) => Run(button.PressCommand);

    private static void Release(JogButton button) => Run(button.ReleaseCommand);

    private static void Run(System.Windows.Input.ICommand? command)
    {
        command.Should().NotBeNull("the jog buttons must be wired before a scenario drives them");
        command!.Execute(null);
        E2EInput.PumpFrame();
    }

    /// <summary>
    /// Wait for the jog line to reach the controller. Commands share the link one at a time
    /// (<see cref="GrblPilot.Core.Grbl.ICommandArbiter"/>), so a jog can be behind a command that
    /// is still being answered - the line is not on the wire the instant the button is pressed.
    /// </summary>
    private static void WaitForJogLines(E2ESession session, int count) =>
        E2EInput.WaitFor(() => SentJogLines(session).Count >= count, DefaultTimeout)
            .Should().BeTrue("the jog line must reach the controller\n" + session.DumpState());

    /// <summary>Picks a step through the panel's own combo box.</summary>
    private static void SelectStep(E2ESession session, int comboIndex)
    {
        ComboBox combo = session.Window.FindAll<JogView>().Single().FindAll<ComboBox>().Single();
        combo.SelectedIndex = comboIndex;
        E2EInput.PumpFrame();
    }

    private static void SelectContinuous(E2ESession session)
    {
        SelectStep(session, JogViewModel.ContinuousIndex);
        session.Main.Jog.IsContinuous.Should().BeTrue(
            "the first combo entry is continuous jogging — the panel and the ViewModel must agree");
    }

    /// <summary>The jog lines ($J=) the controller received, in order.</summary>
    private static List<string> SentJogLines(E2ESession session) =>
        session.Log.Text.Split('\n').Where(l => l.Contains("$J=")).ToList();

    /// <summary>The jog rows are "axis label, minus button, plus button" stacks.</summary>
    private static JogButton FindJogButton(Visual root, string axis, string sign)
    {
        foreach (StackPanel row in root.FindAll<StackPanel>())
        {
            if (row.Children.Count < 3
                || row.Children[0] is not TextBlock label || label.Text != axis
                || row.Children[1] is not JogButton minus || (minus.Content as string) != "-"
                || row.Children[2] is not JogButton plus || (plus.Content as string) != "+")
                continue;

            return sign == "-" ? minus : plus;
        }

        throw new InvalidOperationException($"Jog button {axis}{sign} was not found in the rendered tree.");
    }
}
