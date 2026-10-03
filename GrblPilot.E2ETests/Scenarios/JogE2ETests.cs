using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// Jogging is the shortest path from "a click" to "the machine moved": the button sends
/// <c>$J=</c> over TCP and the DRO shows the new position only because the app polls status.
/// </summary>
[Collection(E2ECollection.Name)]
public class JogE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    [AvaloniaFact]
    public void XPlusClick_MovesTheMachine_AndTheDroFollows()
    {
        RunScenario("jog-x-plus-moves-machine", session =>
        {
            session.Connect(DefaultTimeout).Should().BeTrue(
                "jogging needs a connection\n" + session.DumpState());
            session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                "the DRO must be live before jogging\n" + session.DumpState());

            // A 1 mm step, so the move is visible regardless of the default step preset.
            session.Main.Jog.JogStepIndex = 4;

            // Open the jog panel by clicking its toolbar toggle, then click X+.
            Control jogToggle = session.Window.FindAll<ToggleButton>().Single(t => (t.Content as string) == "J");
            E2EInput.Click(session.Window, jogToggle);

            Control xPlus = FindJogButton(session.Window, "X", "+");
            double before = session.Status.MposX;
            E2EInput.Click(session.Window, xPlus);

            E2EInput.WaitFor(() => session.Status.MposX > before + 0.5, DefaultTimeout)
                .Should().BeTrue(
                    $"clicking jog X+ must move the machine (before={before:F3})\n" + session.DumpState());
        });
    }

    /// <summary>The jog rows are "axis label, minus button, plus button" stacks.</summary>
    private static Control FindJogButton(Visual root, string axis, string sign)
    {
        foreach (StackPanel row in root.FindAll<StackPanel>())
        {
            if (row.Children.Count < 3
                || row.Children[0] is not TextBlock label || label.Text != axis
                || row.Children[1] is not Button minus || (minus.Content as string) != "-"
                || row.Children[2] is not Button plus || (plus.Content as string) != "+")
                continue;

            return sign == "-" ? minus : plus;
        }

        throw new InvalidOperationException($"Jog button {axis}{sign} was not found in the rendered tree.");
    }
}
