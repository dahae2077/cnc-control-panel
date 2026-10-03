using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GrblPilot.E2ETests.Support;
using GrblPilot.UI.ViewModels;
using Xunit.Abstractions;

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
}
