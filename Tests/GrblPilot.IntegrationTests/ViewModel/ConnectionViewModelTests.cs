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

    [Fact]
    public void ConnectingEvent_UpdatesConnectionStateAndDisablesConnectCommand_ViaDispatcher()
    {
        var commService = Substitute.For<ICommunicationService>();
        var queued = new List<Action>();
        var dispatcher = Substitute.For<GrblPilot.UI.Services.IUiDispatcher>();
        dispatcher.When(d => d.Post(Arg.Any<Action>())).Do(call => queued.Add(call.Arg<Action>()));

        var vm = new ConnectionViewModel(commService, dispatcher: dispatcher);
        vm.ConnectionState.Should().Be(ConnectionDialogState.Disconnected);
        vm.ConnectCommand.CanExecute(null).Should().BeTrue();

        commService.Connecting += Raise.Event();
        queued.Should().HaveCount(1);
        vm.IsConnecting.Should().BeFalse("must wait for the UI dispatcher");

        queued[0]();
        vm.IsConnecting.Should().BeTrue();
        vm.IsConnected.Should().BeFalse();
        vm.ConnectionState.Should().Be(ConnectionDialogState.Connecting);
        vm.CanConnect.Should().BeFalse();
        vm.ConnectCommand.CanExecute(null).Should().BeFalse();

        commService.Connected += Raise.Event();
        queued[1]();
        vm.IsConnecting.Should().BeFalse();
        vm.IsConnected.Should().BeTrue();
        vm.ConnectionState.Should().Be(ConnectionDialogState.Connected);
        vm.CanConnect.Should().BeFalse();
        vm.ConnectCommand.CanExecute(null).Should().BeFalse();

        commService.Disconnected += Raise.Event();
        queued[2]();
        vm.IsConnecting.Should().BeFalse();
        vm.IsConnected.Should().BeFalse();
        vm.ConnectionState.Should().Be(ConnectionDialogState.Disconnected);
        vm.CanConnect.Should().BeTrue();
        vm.ConnectCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void InitialState_ReflectsServiceIsConnecting()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.IsConnecting.Returns(true);

        var vm = new ConnectionViewModel(commService);

        vm.IsConnecting.Should().BeTrue();
        vm.IsConnected.Should().BeFalse();
        vm.ConnectionState.Should().Be(ConnectionDialogState.Connecting);
        vm.ConnectCommand.CanExecute(null).Should().BeFalse();
    }

    [Fact]
    public void StartDiscoveryPolling_PreservesIsConnectingState()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.IsConnecting.Returns(true);
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<DiscoveredController>>([]));

        var vm = new ConnectionViewModel(commService, discoveryService: discovery);
        vm.IsConnecting.Should().BeTrue();

        vm.StartDiscoveryPolling(TimeSpan.FromHours(1));
        try
        {
            vm.IsConnecting.Should().BeTrue();
            vm.ConnectionState.Should().Be(ConnectionDialogState.Connecting);
            vm.ConnectCommand.CanExecute(null).Should().BeFalse();
        }
        finally
        {
            vm.StopDiscoveryPolling();
        }
    }

    [Fact]
    public async Task RefreshSerialPorts_PopulatesAvailablePortsAndUpdatesControllerNames()
    {
        var commService = Substitute.For<ICommunicationService>();
        var serialPorts = Substitute.For<ISerialPortService>();
        serialPorts.GetAvailablePortNames().Returns(["COM3", "COM7"]);
        serialPorts.TryReadControllerNameAsync("COM3", 115200, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>("grblHAL-Mill"));
        serialPorts.TryReadControllerNameAsync("COM7", 115200, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<string?>(null));

        var vm = new ConnectionViewModel(commService, serialPortService: serialPorts);

        vm.RefreshSerialPorts();
        await Task.Delay(50);

        vm.AvailablePorts.Select(p => p.DisplayName)
            .Should().Equal("COM3 (grblHAL-Mill)", "COM7");
        vm.SelectedSerialPort?.PortName.Should().Be("COM3");
        vm.SelectedSerialPort?.DisplayName.Should().Be("COM3 (grblHAL-Mill)");
        vm.PortName.Should().Be("COM3");
        vm.ConnectionString.Should().Be("COM3");
    }

    [Fact]
    public void RefreshSerialPorts_PreservesExistingSelection_AndClearsWhenNoneAvailable()
    {
        var commService = Substitute.For<ICommunicationService>();
        var serialPorts = Substitute.For<ISerialPortService>();
        serialPorts.GetAvailablePortNames().Returns(["COM3", "COM7"]);

        var vm = new ConnectionViewModel(commService, serialPortService: serialPorts)
        {
            PortName = "COM7"
        };

        vm.RefreshSerialPorts();

        vm.SelectedSerialPort?.PortName.Should().Be("COM7");
        vm.PortName.Should().Be("COM7");

        serialPorts.GetAvailablePortNames().Returns([]);
        vm.RefreshSerialPorts();

        vm.AvailablePorts.Should().BeEmpty();
        vm.SelectedSerialPort.Should().BeNull();
    }

    [Fact]
    public async Task ManualConnectionExpanded_DisablesDiscoveredList_AndConnectUsesManualSettings()
    {
        var commService = Substitute.For<ICommunicationService>();
        var vm = new ConnectionViewModel(commService);
        var discovered = new DiscoveredController(
            Type: "grblHAL",
            Ip: "192.168.0.32",
            Mask: "255.255.255.0",
            Gateway: "192.168.0.1",
            Mac: "AA:BB:CC:DD:EE:FF",
            Host: "grblHAL",
            IsDhcp: true,
            TelnetPort: 23,
            HttpPort: 80,
            WebSocketPort: 0,
            FtpPort: 0);

        vm.DiscoveredControllers.Add(discovered);
        vm.SelectedDiscoveredController = discovered;
        vm.IsDiscoveredListEnabled.Should().BeTrue();
        vm.StreamType.Should().Be(StreamType.Tcp);
        vm.ConnectionString.Should().Be("192.168.0.32:23");

        // Opening manual connection disables the top list.
        vm.IsManualConnectionExpanded = true;
        vm.IsDiscoveredListEnabled.Should().BeFalse();

        // Changing manual settings and pressing Connect connects via manual settings.
        vm.StreamType = StreamType.Serial;
        vm.PortName = "COM5";

        await vm.ConnectCommand.ExecuteAsync(null);
        await commService.Received(1).ConnectAsync(StreamType.Serial, "COM5", Arg.Any<CancellationToken>());

        // Collapsing manual connection re-enables the list and re-applies the selected discovered item.
        vm.IsManualConnectionExpanded = false;
        vm.IsDiscoveredListEnabled.Should().BeTrue();
        vm.StreamType.Should().Be(StreamType.Tcp);
        vm.ConnectionString.Should().Be("192.168.0.32:23");
    }

    [Fact]
    public async Task ManualConnectionExpanded_PausesUdpDiscoveryPolling_AndResumesOnCollapse()
    {
        var commService = Substitute.For<ICommunicationService>();
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        int calls = 0;
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                Interlocked.Increment(ref calls);
                return Task.FromResult<IReadOnlyList<DiscoveredController>>([]);
            });

        var vm = new ConnectionViewModel(commService, discoveryService: discovery);
        vm.StartDiscoveryPolling(TimeSpan.FromHours(1));
        try
        {
            await Task.Delay(30);
            calls.Should().Be(1);

            vm.IsManualConnectionExpanded = true;
            await Task.Delay(30);
            calls.Should().Be(1, "expanding manual connection pauses discovery");

            vm.IsManualConnectionExpanded = false;
            await Task.Delay(30);
            calls.Should().Be(2, "collapsing manual connection resumes discovery");
        }
        finally
        {
            vm.StopDiscoveryPolling();
        }
    }

    [Fact]
    public async Task SuccessfulManualSerialConnect_SavesProfileAndRestoresNextTime()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.ConnectAsync(StreamType.Serial, "COM5", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                commService.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        LastConnectionProfile? saved = null;
        var store = Substitute.For<ILastConnectionStore>();
        store.When(s => s.Save(Arg.Any<LastConnectionProfile>()))
            .Do(call => saved = call.Arg<LastConnectionProfile>());

        var vm = new ConnectionViewModel(commService, lastConnectionStore: store)
        {
            IsManualConnectionExpanded = true,
            StreamType = StreamType.Serial,
            PortName = "COM5",
            BaudRate = 230400,
        };

        await vm.ConnectCommand.ExecuteAsync(null);

        saved.Should().Be(new LastConnectionProfile(
            IsManual: true,
            StreamType: StreamType.Serial,
            ConnectionString: "COM5",
            BaudRate: 230400));

        // Next app startup loads the saved profile.
        store.Load().Returns(saved);
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        var nextVm = new ConnectionViewModel(Substitute.For<ICommunicationService>(), discoveryService: discovery, lastConnectionStore: store);

        nextVm.IsManualConnectionExpanded.Should().BeTrue();
        nextVm.StreamType.Should().Be(StreamType.Serial);
        nextVm.PortName.Should().Be("COM5");
        nextVm.ConnectionString.Should().Be("COM5");
        nextVm.BaudRate.Should().Be(230400);

        // Discovery polling must not run when restored to manual mode.
        nextVm.StartDiscoveryPolling(TimeSpan.FromHours(1));
        await Task.Delay(30);
        nextVm.StopDiscoveryPolling();
        await discovery.DidNotReceiveWithAnyArgs().DiscoverAsync(default, default, default);
    }

    [Fact]
    public async Task SuccessfulManualTcpConnect_SavesProfileAndRestoresNextTime()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.ConnectAsync(StreamType.Tcp, "192.168.0.30:8887", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                commService.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        LastConnectionProfile? saved = null;
        var store = Substitute.For<ILastConnectionStore>();
        store.When(s => s.Save(Arg.Any<LastConnectionProfile>()))
            .Do(call => saved = call.Arg<LastConnectionProfile>());

        var vm = new ConnectionViewModel(commService, lastConnectionStore: store)
        {
            IsManualConnectionExpanded = true,
            StreamType = StreamType.Tcp,
            Host = "192.168.0.30",
            Port = 8887,
        };

        await vm.ConnectCommand.ExecuteAsync(null);

        saved.Should().NotBeNull();
        saved!.IsManual.Should().BeTrue();
        saved.StreamType.Should().Be(StreamType.Tcp);
        saved.ConnectionString.Should().Be("192.168.0.30:8887");

        store.Load().Returns(saved);
        var nextVm = new ConnectionViewModel(Substitute.For<ICommunicationService>(), lastConnectionStore: store);

        nextVm.IsManualConnectionExpanded.Should().BeTrue();
        nextVm.StreamType.Should().Be(StreamType.Tcp);
        nextVm.Host.Should().Be("192.168.0.30");
        nextVm.Port.Should().Be(8887);
        nextVm.ConnectionString.Should().Be("192.168.0.30:8887");
    }

    [Fact]
    public async Task FailedConnect_DoesNotOverwriteLastSuccessfulProfile()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.LastError.Returns("Connection refused");
        var store = Substitute.For<ILastConnectionStore>();

        var vm = new ConnectionViewModel(commService, lastConnectionStore: store)
        {
            IsManualConnectionExpanded = true,
            StreamType = StreamType.Tcp,
            Host = "10.0.0.9",
            Port = 9999,
        };

        await vm.ConnectCommand.ExecuteAsync(null);

        store.DidNotReceiveWithAnyArgs().Save(default!);
    }

    [Fact]
    public async Task SuccessfulDiscoveredConnect_SavesNonManualProfile()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.ConnectAsync(StreamType.Tcp, "192.168.0.50:23", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                commService.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        LastConnectionProfile? saved = null;
        var store = Substitute.For<ILastConnectionStore>();
        store.When(s => s.Save(Arg.Any<LastConnectionProfile>()))
            .Do(call => saved = call.Arg<LastConnectionProfile>());

        var board = new DiscoveredController(
            "grblHAL", "192.168.0.50", "255.255.255.0", "192.168.0.1", "00:08:dc:12:34:56", "lathe-1", true, 23, 0, 0, 0);

        var vm = new ConnectionViewModel(commService, lastConnectionStore: store);
        await vm.ConnectControllerCommand.ExecuteAsync(board);

        saved.Should().NotBeNull();
        saved!.IsManual.Should().BeFalse();
        saved.StreamType.Should().Be(StreamType.Tcp);
        saved.ConnectionString.Should().Be("192.168.0.50:23");
    }

    [Fact]
    public async Task ConnectSimulatorCommand_StartsSimulatorAndConnectsOverTcp_AndStopsOnDisconnect()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.ConnectAsync(StreamType.Tcp, "127.0.0.1:45678", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                commService.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        var simulator = Substitute.For<IFirmwareSimulatorRunner>();
        simulator.IsAvailable.Returns(true);
        simulator.StartAsync(Arg.Any<CancellationToken>()).Returns("127.0.0.1:45678");

        var vm = new ConnectionViewModel(commService, simulatorRunner: simulator);
        vm.IsSimulatorAvailable.Should().BeTrue();
        vm.ConnectSimulatorCommand.CanExecute(null).Should().BeTrue();

        await vm.ConnectSimulatorCommand.ExecuteAsync(null);

        await simulator.Received(1).StartAsync(Arg.Any<CancellationToken>());
        await commService.Received(1).ConnectAsync(StreamType.Tcp, "127.0.0.1:45678", Arg.Any<CancellationToken>());
        vm.IsConnected.Should().BeTrue();
        vm.IsManualConnectionExpanded.Should().BeFalse();
        vm.SelectedDiscoveredController.Should().Be(ConnectionViewModel.BuiltInSimulatorItem);

        commService.Disconnected += Raise.Event();
        simulator.Received(1).Stop();
    }

    [Fact]
    public async Task ConnectSimulatorCommand_StopsSimulatorWhenConnectFails()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.LastError.Returns("Connection refused");

        var simulator = Substitute.For<IFirmwareSimulatorRunner>();
        simulator.IsAvailable.Returns(true);
        simulator.StartAsync(Arg.Any<CancellationToken>()).Returns("127.0.0.1:45678");

        var vm = new ConnectionViewModel(commService, simulatorRunner: simulator);

        await vm.ConnectSimulatorCommand.ExecuteAsync(null);

        vm.IsConnected.Should().BeFalse();
        vm.LastError.Should().Be("Connection refused");
        simulator.Received(1).Stop();
    }

    [Fact]
    public void ConnectSimulatorCommand_DisabledWhenSimulatorUnavailable()
    {
        var simulator = Substitute.For<IFirmwareSimulatorRunner>();
        simulator.IsAvailable.Returns(false);

        var vm = new ConnectionViewModel(Substitute.For<ICommunicationService>(), simulatorRunner: simulator);

        vm.IsSimulatorAvailable.Should().BeFalse();
        vm.ConnectSimulatorCommand.CanExecute(null).Should().BeFalse();
        vm.ManualConnectionModes.Should().Equal(ManualConnectionMode.Serial, ManualConnectionMode.Tcp);
        vm.DiscoveredControllers.Should().NotContain(c => c.IsSimulator);
    }

    [Fact]
    public async Task DiscoveredSimulator_ConnectsViaPrimaryCommand_SavesAndRestores()
    {
        var commService = Substitute.For<ICommunicationService>();
        commService.ConnectAsync(StreamType.Tcp, "127.0.0.1:45678", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                commService.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        var simulator = Substitute.For<IFirmwareSimulatorRunner>();
        simulator.IsAvailable.Returns(true);
        simulator.StartAsync(Arg.Any<CancellationToken>()).Returns("127.0.0.1:45678");

        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([]);

        LastConnectionProfile? saved = null;
        var store = Substitute.For<ILastConnectionStore>();
        store.When(s => s.Save(Arg.Any<LastConnectionProfile>()))
            .Do(call => saved = call.Arg<LastConnectionProfile>());

        var vm = new ConnectionViewModel(commService, discovery, lastConnectionStore: store, simulatorRunner: simulator);
        vm.ManualConnectionModes.Should().Equal(ManualConnectionMode.Serial, ManualConnectionMode.Tcp);
        vm.DiscoveredControllers.Should().Contain(c => c.IsSimulator);

        await vm.DiscoverCommand.ExecuteAsync(null);
        vm.DiscoveredControllers.Should().Contain(ConnectionViewModel.BuiltInSimulatorItem);

        vm.SelectedDiscoveredController = ConnectionViewModel.BuiltInSimulatorItem;
        await vm.ConnectCommand.ExecuteAsync(null);

        await simulator.Received(1).StartAsync(Arg.Any<CancellationToken>());
        await commService.Received(1).ConnectAsync(StreamType.Tcp, "127.0.0.1:45678", Arg.Any<CancellationToken>());
        saved.Should().NotBeNull();
        saved!.IsManual.Should().BeFalse();
        saved.IsSimulator.Should().BeTrue();

        store.Load().Returns(saved);
        var nextVm = new ConnectionViewModel(
            Substitute.For<ICommunicationService>(),
            discovery,
            lastConnectionStore: store,
            simulatorRunner: simulator);

        nextVm.IsManualConnectionExpanded.Should().BeFalse();
        nextVm.SelectedDiscoveredController.Should().Be(ConnectionViewModel.BuiltInSimulatorItem);
    }
}
