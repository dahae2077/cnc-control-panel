/*
 * ConnectionViewModelTests.cs - part of GrblPilot integration tests
 *
 * The connection ViewModel's link contract: which transports it offers, and how the stream type and
 * the operator's host / port become the single connection string the communication service opens.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Connection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins the IP-connection surface: telnet, raw TCP and WebSocket are all selectable, and the separate
/// host / port fields feed the one connection string the service consumes — including the
/// <c>ws://</c> scheme the WebSocket transport needs.
/// </summary>
public class ConnectionViewModelTests
{
    private static ConnectionViewModel Create() => new(Substitute.For<ICommunicationService>());

    [Fact]
    public void Offers_OnlySerialAndTcp()
    {
        Create().StreamTypes.Should().Equal(StreamType.Serial, StreamType.Tcp);
    }

    [Fact]
    public void Defaults_ToSerial()
    {
        var vm = Create();

        vm.StreamType.Should().Be(StreamType.Serial);
        vm.IsSerial.Should().BeTrue();
        vm.IsNetwork.Should().BeFalse();
        vm.ConnectionString.Should().Be("COM1");
    }

    [Theory]
    [InlineData(StreamType.Telnet, 23)]
    [InlineData(StreamType.Tcp, 8887)]
    [InlineData(StreamType.WebSocket, 81)]
    public void SwitchingToANetworkTransport_DefaultsThePort(StreamType type, int expectedPort)
    {
        var vm = Create();

        vm.StreamType = type;

        vm.IsNetwork.Should().BeTrue();
        vm.IsSerial.Should().BeFalse();
        vm.Host.Should().Be("192.168.1.1");
        vm.Port.Should().Be(expectedPort);
    }

    [Fact]
    public void WebSocket_ConnectionString_CarriesTheScheme()
    {
        var vm = Create();

        vm.StreamType = StreamType.WebSocket;

        vm.ConnectionString.Should().Be("ws://192.168.1.1:81");
    }

    [Fact]
    public void HostAndPort_ComposeTheConnectionString()
    {
        var vm = Create();
        vm.StreamType = StreamType.Tcp;

        vm.Host = "10.0.0.5";
        vm.Port = 7000;

        vm.ConnectionString.Should().Be("10.0.0.5:7000");
    }

    [Fact]
    public void WebSocket_HostAndPort_ComposeAUrl()
    {
        var vm = Create();
        vm.StreamType = StreamType.WebSocket;

        vm.Host = "10.0.0.5";
        vm.Port = 81;

        vm.ConnectionString.Should().Be("ws://10.0.0.5:81");
    }

    [Fact]
    public void SettingTheConnectionString_ParsesIntoHostAndPort()
    {
        // The path the debug auto-connect and the UI scenarios take: assign the string directly, as
        // SimulatorFixture.ConnectionString does ("host:port").
        var vm = Create();
        vm.StreamType = StreamType.Tcp;

        vm.ConnectionString = "192.168.9.9:2323";

        vm.Host.Should().Be("192.168.9.9");
        vm.Port.Should().Be(2323);
    }

    [Fact]
    public void SettingAWebSocketUrl_ParsesIntoHostAndPort()
    {
        var vm = Create();
        vm.StreamType = StreamType.WebSocket;

        vm.ConnectionString = "ws://192.168.9.9:81";

        vm.Host.Should().Be("192.168.9.9");
        vm.Port.Should().Be(81);
    }

    [Fact]
    public void Serial_UsesThePortName()
    {
        var vm = Create();

        vm.PortName = "COM7";

        vm.ConnectionString.Should().Be("COM7");
        vm.IsSerial.Should().BeTrue();
    }

    [Fact]
    public void NetworkPort_FallsBackToTheTypeDefault_WhenTheStringHasNone()
    {
        var vm = Create();
        vm.StreamType = StreamType.Tcp;

        vm.ConnectionString = "192.168.1.50";

        vm.Host.Should().Be("192.168.1.50");
        vm.Port.Should().Be(8887);
    }

    [Fact]
    public void DisconnectCommand_CanExecuteOnlyWhenConnected()
    {
        var commService = Substitute.For<ICommunicationService>();
        var vm = new ConnectionViewModel(commService);
        int canExecuteChanges = 0;
        vm.DisconnectCommand.CanExecuteChanged += (_, _) => canExecuteChanges++;

        vm.DisconnectCommand.CanExecute(null).Should().BeFalse();

        commService.Connected += Raise.Event();
        vm.DisconnectCommand.CanExecute(null).Should().BeTrue();
        canExecuteChanges.Should().Be(1);

        commService.Disconnected += Raise.Event();
        vm.DisconnectCommand.CanExecute(null).Should().BeFalse();
        canExecuteChanges.Should().Be(2);
    }

    [Fact]
    public void ConnectedAndDisconnected_PostThroughDispatcher()
    {
        var commService = Substitute.For<ICommunicationService>();
        var queued = new List<Action>();
        var dispatcher = Substitute.For<GrblPilot.UI.Services.IUiDispatcher>();
        dispatcher.When(d => d.Post(Arg.Any<Action>())).Do(call => queued.Add(call.Arg<Action>()));

        var vm = new ConnectionViewModel(commService, dispatcher: dispatcher);

        commService.Connected += Raise.Event();
        queued.Should().HaveCount(1);
        vm.IsConnected.Should().BeFalse("must wait for the UI dispatcher");

        queued[0]();
        vm.IsConnected.Should().BeTrue();
        vm.DisconnectCommand.CanExecute(null).Should().BeTrue();

        commService.Disconnected += Raise.Event();
        queued.Should().HaveCount(2);
        vm.IsConnected.Should().BeTrue();

        queued[1]();
        vm.IsConnected.Should().BeFalse();
        vm.DisconnectCommand.CanExecute(null).Should().BeFalse();
    }
}
