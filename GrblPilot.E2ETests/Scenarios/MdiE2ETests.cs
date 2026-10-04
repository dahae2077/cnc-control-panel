using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

using GrblPilot.UI.Features.Mdi;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// The MDI box is the shortest path from "typing" to "the controller received a line":
/// key input updates the bound text, the send button hands it to the protocol, and the
/// simulator logs it.
/// </summary>
[Collection(E2ECollection.Name)]
public class MdiE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    [AvaloniaFact]
    public void TypingInTheMdiBox_AndSending_ReachesTheController()
    {
        RunScenario("mdi-typing-reaches-controller", session =>
        {
            session.Connect(DefaultTimeout).Should().BeTrue(
                "MDI needs a connection\n" + session.DumpState());
            session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                "the link must be live before sending\n" + session.DumpState());

            MDIViewModel mdi = session.Main.MDI;
            TextBox input = session.Window.FindAll<TextBox>().First(t => t.DataContext is MDIViewModel);

            E2EInput.Type(session.Window, input, "G4 P0");
            mdi.MdiText.Should().Be("G4 P0", "typing must reach the bound property");

            Control send = session.Window.FindAll<Button>()
                .First(b => ReferenceEquals(b.Command, mdi.SendMDICommand));
            E2EInput.Click(session.Window, send);

            E2EInput.WaitFor(() => session.Log.Contains("G4 P0"), DefaultTimeout)
                .Should().BeTrue(
                    "the typed line must reach the controller simulator\n" + session.DumpState());

            // The response is recorded once the command's round trip completes.
            E2EInput.WaitFor(() => mdi.ResponseHistory.Contains("> G4 P0"), DefaultTimeout)
                .Should().BeTrue(
                    "the command and its response must appear in the MDI history\n" + session.DumpState());
        });
    }

    /// <summary>
    /// The MDI box as a command line: a command that was sent comes back with ↑, and what is
    /// typed is completed from it — Tab takes the hint, and sending that reaches the controller
    /// again. Driving the ViewModel's commands keeps the scenario free of injected input.
    /// </summary>
    [AvaloniaFact]
    public void RecalledCommand_AndCompletion_ReachTheController()
    {
        RunScenario("mdi-history-reaches-controller", session =>
        {
            session.Connect(DefaultTimeout).Should().BeTrue(
                "MDI needs a connection\n" + session.DumpState());
            session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                "the link must be live before sending\n" + session.DumpState());

            MDIViewModel mdi = session.Main.MDI;

            mdi.MdiText = "G4 P0";
            mdi.SendMDICommand.Execute(null);
            E2EInput.WaitFor(() => mdi.ResponseHistory.Contains("> G4 P0"), DefaultTimeout)
                .Should().BeTrue("the first command must go out\n" + session.DumpState());

            // ↑ brings the command back…
            mdi.RecallPreviousCommand.Execute(null);
            mdi.MdiText.Should().Be("G4 P0", "the sent command is the history");

            // …and a prefix of it is completed by Tab.
            mdi.MdiText = "G4 P";
            mdi.Suggestion.Should().Be("G4 P0");
            mdi.AcceptSuggestionCommand.Execute(null);
            mdi.MdiText.Should().Be("G4 P0", "Tab takes the completion");

            mdi.SendMDICommand.Execute(null);
            E2EInput.WaitFor(() => mdi.ResponseHistory.Count(r => r == "> G4 P0") == 2, DefaultTimeout)
                .Should().BeTrue(
                    "the recalled command must reach the controller again\n" + session.DumpState());

            // A command may be written over several lines; sending takes them one by one.
            mdi.MdiText = "G4 P0\nG4 P1";
            mdi.SendMDICommand.Execute(null);

            E2EInput.WaitFor(() => mdi.ResponseHistory.Contains("> G4 P1"), DefaultTimeout)
                .Should().BeTrue(
                    "every line of a multi-line command must be sent\n" + session.DumpState());
            session.Log.Contains("G4 P1").Should().BeTrue(
                "and they must reach the controller\n" + session.DumpState());

            mdi.RecallPreviousCommand.Execute(null);
            mdi.MdiText.Should().Be("G4 P1", "each sent line is recallable on its own");
        });
    }
}
