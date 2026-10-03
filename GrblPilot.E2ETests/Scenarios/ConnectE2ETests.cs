using Avalonia.Headless.XUnit;
using GrblPilot.Core.Grbl;
using GrblPilot.E2ETests.Support;
using Xunit.Abstractions;

namespace GrblPilot.E2ETests.Scenarios;

/// <summary>
/// Connecting from the UI must reach the controller and start the live readouts — the
/// status readings only move because the application polls for them.
/// </summary>
[Collection(E2ECollection.Name)]
public class ConnectE2ETests(ITestOutputHelper output) : E2ETestBase(output)
{
    [AvaloniaFact]
    public void ToolbarConnect_ReachesTheController_AndStatusStartsFlowing()
    {
        RunScenario("connect-via-toolbar", session =>
        {
            session.ConnectViaToolbar(DefaultTimeout).Should().BeTrue(
                "clicking the toolbar connect button must open the connection\n" + session.DumpState());

            session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                "a status report must come back over TCP (polling service)\n" + session.DumpState());

            session.Status.GrblState.Should().Be(GrblStates.Idle);
        });
    }

    [AvaloniaFact]
    public void ConnectedState_IsRenderedInTheStatusBar()
    {
        RunScenario("status-bar-renders-state", session =>
        {
            session.Connect(DefaultTimeout).Should().BeTrue(
                "connecting through the app command must succeed\n" + session.DumpState());

            session.WaitForStatusReport(DefaultTimeout).Should().BeTrue(
                "the controller state must arrive before it can be rendered\n" + session.DumpState());

            string rendered = session.Window.TextDump();
            rendered.Should().Contain("Idle",
                $"the status bar must show the controller state, but showed: {rendered}");
        });
    }

    [AvaloniaFact]
    public void DisconnectedRun_Reports_ADefaultState()
    {
        RunScenario("no-connection-shows-unknown", session =>
        {
            // Nothing was connected: the state must stay "Unknown" rather than looking alive.
            E2EInput.WaitFor(() => false, TimeSpan.FromMilliseconds(300));

            session.Connection.IsConnected.Should().BeFalse();
            session.Status.GrblState.Should().Be(GrblStates.Unknown);
        });
    }
}
