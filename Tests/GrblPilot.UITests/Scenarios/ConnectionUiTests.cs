/*
 * ConnectionUiTests.cs - part of GrblPilot UI tests
 *
 * Contract: the app really talks to a controller. The simulator runs in this process, the
 * app connects over a real TCP socket, and the shell shows what came back.
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using GrblPilot.App.Features.MachineStatus;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

/// <summary>
/// The scenarios that make the real path real: no communication double, a real socket, the production
/// protocol stack, and the rendered shell as the assertion surface.
/// </summary>
/// <remarks>
/// This is where <c>StatusPollingService</c> stops being a registration and becomes behaviour: the
/// controller only answers when asked, so a state other than <c>Unknown</c> on screen can only come
/// from the poll loop.
/// </remarks>
[Collection(UiCollection.Name)]
public sealed class ConnectionUiTests(ITestOutputHelper output) : UiTestBase(output)
{
    [Fact]
    public void ConnectingToAController_StartsPollingAndTheShellShowsTheState() =>
        RunScenario("connect-status-poll", (session, artifacts) =>
        {
            using var simulator = new SimulatorFixture(session.Log);
            session.Log.Write($"connect: aiming at {simulator.ConnectionString}");

            // Aim the connection bar at the simulator, then press its own Connect button.
            session.Main.Connection.StreamType = StreamType.Tcp;
            session.Main.Connection.ConnectionString = simulator.ConnectionString;
            session.Ui.Pump();

            session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenConnectionSettingsCommand.Execute(null),
                window => new Ui(window).Invoke("connection.button.connect"));

            session.Ui.WaitFor(() => session.Main.Connection.IsConnected, TimeSpan.FromSeconds(5))
                .Should().BeTrue($"the app must connect to {simulator.ConnectionString}");

            // The controller answers only when it is asked: this is the poll loop talking.
            session.Ui.WaitFor(() => session.Main.Status.State != ControllerStatus.Unknown,
                TimeSpan.FromSeconds(5)).Should().BeTrue(
                "StatusPollingService must ask for a status report once a stream is open");

            session.Ui.Text("status.text.state").Should().Be("Idle",
                "the state the controller reported must reach the rendered status bar");

            string rxBuffer = session.Ui.Text("status.text.rxBuffer") ?? string.Empty;
            string planBuffer = session.Ui.Text("status.text.planBuffer") ?? string.Empty;
            int.TryParse(rxBuffer, out int freeRx).Should().BeTrue($"Rx buffer must be a number: '{rxBuffer}'");
            int.TryParse(planBuffer, out int freePlan).Should().BeTrue($"Plan buffer must be a number: '{planBuffer}'");

            // The DRO is the panel the operator reads: same report, one more hop (VM -> view).
            UiViewHost.OnInactiveWindow(session, new DROControl(), session.Main.Status, ui =>
            {
                ui.IsVisibleAndSized("dro.text.x").Should().BeTrue();
                ui.Text("dro.text.x").Should().Be("0.000",
                    "the simulator sits at the origin, so the work position reads zero");
            });

            session.Ui.Capture(artifacts.ScreenPath);
            Output.WriteLine($"connected to {simulator.ConnectionString}; " +
                             $"state='{session.Ui.Text("status.text.state")}' " +
                             $"Rx={freeRx} Plan={freePlan}");

            session.Main.Connection.DisconnectCommand.Execute(null);
            session.Ui.Pump();
        });

    [Fact]
    public void TheConnectionBar_ReflectsTheOpenStream() =>
        RunScenario("connect-bar-state", (session, _) =>
        {
            using var simulator = new SimulatorFixture(session.Log);

            session.Main.Connection.StreamType = StreamType.Tcp;
            session.Main.Connection.ConnectionString = simulator.ConnectionString;
            session.Ui.Pump();

            session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenConnectionSettingsCommand.Execute(null),
                window => new Ui(window).Invoke("connection.button.connect"));

            session.Ui.WaitFor(() => session.Main.Connection.IsConnected, TimeSpan.FromSeconds(5))
                .Should().BeTrue();

            // The dialog must disable Connect while connected and must not render a Disconnect button.
            session.Ui.RunModal(
                () => session.Main.ToolWindows!.OpenConnectionSettingsCommand.Execute(null),
                window =>
                {
                    var ui = new Ui(window);
                    ui.Require<System.Windows.Controls.Button>("connection.button.connect")
                        .IsEnabled.Should().BeFalse("a second connect makes no sense while connected");
                    ui.Find("connection.button.disconnect")
                        .Should().BeNull("the connection dialog does not include a Disconnect button");
                });

            session.Main.Connection.DisconnectCommand.Execute(null);
            session.Ui.Pump();
        });

    [Fact]
    public void ConnectButton_ReflectsConnectionStateTransitions() =>
        RunScenario("connect-button-state", (session, _) =>
        {
            var commService = NSubstitute.Substitute.For<GrblPilot.Infrastructure.ICommunicationService>();
            var vm = new GrblPilot.UI.Features.Connection.ConnectionViewModel(commService);
            var expectedConnect = System.Windows.Application.Current.TryFindResource("Connection_ConnectButton") as string;
            var expectedConnecting = System.Windows.Application.Current.TryFindResource("Connection_Connecting") as string;
            var expectedConnected = System.Windows.Application.Current.TryFindResource("Connection_Connected") as string;

            UiViewHost.OnInactiveWindow(session, new GrblPilot.App.Features.Connection.ConnectionView(), vm, ui =>
            {
                var btn = ui.Require<System.Windows.Controls.Button>("connection.button.connect");
                btn.Content.Should().Be(expectedConnect);
                btn.IsEnabled.Should().BeTrue();

                commService.Connecting += NSubstitute.Raise.Event();
                ui.Pump();
                btn.Content.Should().Be(expectedConnecting);
                btn.IsEnabled.Should().BeFalse();

                commService.Connected += NSubstitute.Raise.Event();
                ui.Pump();
                btn.Content.Should().Be(expectedConnected);
                btn.IsEnabled.Should().BeFalse();

                commService.Disconnected += NSubstitute.Raise.Event();
                ui.Pump();
                btn.Content.Should().Be(expectedConnect);
                btn.IsEnabled.Should().BeTrue();
            });
        });
}
