/*
 * ConnectionDiscoveryTests.cs - part of GrblPilot integration tests
 *
 * Verifies ConnectionViewModel integration with IGrblHalDiscoveryService.
 */

using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Connection;

namespace GrblPilot.IntegrationTests.ViewModel;

public class ConnectionDiscoveryTests
{
    private static readonly DiscoveredController TelnetBoard = new(
        "grblHAL", "192.168.0.50", "255.255.255.0", "192.168.0.1", "00:08:dc:12:34:56", "lathe-1", true, 23, 0, 0, 0);

    private static readonly DiscoveredController TelnetBoard2 = new(
        "grblHAL", "192.168.0.60", "255.255.255.0", "192.168.0.1", "00:08:dc:12:34:57", "mill-1", false, 2323, 80, 0, 0);

    private static readonly DiscoveredController HttpOnlyBoard = new(
        "grblHAL", "192.168.0.70", "255.255.255.0", "192.168.0.1", "00:08:dc:12:34:58", "web-only", false, 0, 80, 0, 0);

    [Fact]
    public async Task DiscoverCommand_PopulatesListAndAppliesPreferredEndpoint()
    {
        var comm = Substitute.For<ICommunicationService>();
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([TelnetBoard, TelnetBoard2]);

        var vm = new ConnectionViewModel(comm, discovery);
        await vm.DiscoverCommand.ExecuteAsync(null);

        vm.DiscoveredControllers.Should().HaveCount(2);
        vm.SelectedDiscoveredController.Should().Be(TelnetBoard);
        vm.StreamType.Should().Be(StreamType.Tcp);
        vm.ConnectionString.Should().Be("192.168.0.50:23");
    }

    [Fact]
    public async Task SelectingDifferentController_UpdatesEndpoint()
    {
        var comm = Substitute.For<ICommunicationService>();
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([TelnetBoard, TelnetBoard2]);

        var vm = new ConnectionViewModel(comm, discovery);
        await vm.DiscoverCommand.ExecuteAsync(null);

        vm.SelectedDiscoveredController = TelnetBoard2;

        vm.StreamType.Should().Be(StreamType.Tcp);
        vm.ConnectionString.Should().Be("192.168.0.60:2323");
    }

    [Fact]
    public async Task TryAutoConnectDiscoveredAsync_ConnectsToFirstConnectableController()
    {
        var comm = Substitute.For<ICommunicationService>();
        comm.ConnectAsync(StreamType.Tcp, "192.168.0.50:23", Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                comm.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([HttpOnlyBoard, TelnetBoard]);

        var vm = new ConnectionViewModel(comm, discovery);
        bool connected = await vm.TryAutoConnectDiscoveredAsync();

        connected.Should().BeTrue();
        vm.IsConnected.Should().BeTrue();
        await comm.Received(1).ConnectAsync(StreamType.Tcp, "192.168.0.50:23", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TryAutoConnectDiscoveredAsync_OnlyHttpBoard_DoesNotConnect()
    {
        var comm = Substitute.For<ICommunicationService>();
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([HttpOnlyBoard]);

        var vm = new ConnectionViewModel(comm, discovery);
        bool connected = await vm.TryAutoConnectDiscoveredAsync();

        connected.Should().BeFalse();
        await comm.DidNotReceiveWithAnyArgs().ConnectAsync(default, default!, default);
    }

    [Fact]
    public async Task ConnectControllerCommand_ConnectsAndClosesDialogOnSuccess()
    {
        var comm = Substitute.For<ICommunicationService>();
        comm.ConnectAsync(StreamType.Tcp, "192.168.0.50:23", Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                comm.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        var vm = new ConnectionViewModel(comm);
        bool closed = false;
        vm.OnClose = () => closed = true;

        await vm.ConnectControllerCommand.ExecuteAsync(TelnetBoard);

        vm.IsConnected.Should().BeTrue();
        closed.Should().BeTrue();
    }

    [Fact]
    public async Task ConnectControllerCommand_DoesNotCloseDialogOnFailure()
    {
        var comm = Substitute.For<ICommunicationService>();
        comm.LastError.Returns("Connection refused");

        var vm = new ConnectionViewModel(comm);
        bool closed = false;
        vm.OnClose = () => closed = true;

        await vm.ConnectControllerCommand.ExecuteAsync(TelnetBoard);

        vm.IsConnected.Should().BeFalse();
        closed.Should().BeFalse();
        vm.LastError.Should().Be("Connection refused");
    }

    [Fact]
    public async Task StartDiscoveryPolling_ShowsInitialFlagOnlyOnce_AndPollsRepeatedly()
    {
        var comm = Substitute.For<ICommunicationService>();
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        int callCount = 0;
        var initialFlagHistory = new List<bool>();
        var secondScanDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var vm = new ConnectionViewModel(comm, discovery);
        var listUpdated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.DiscoveredControllers.CollectionChanged += (_, _) =>
        {
            if (vm.DiscoveredControllers.Count == 1)
                listUpdated.TrySetResult();
        };

        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                initialFlagHistory.Add(vm.IsInitialDiscovering);
                int current = Interlocked.Increment(ref callCount);
                if (current == 1)
                    return Task.FromResult<IReadOnlyList<DiscoveredController>>([]);

                secondScanDone.TrySetResult();
                return Task.FromResult<IReadOnlyList<DiscoveredController>>([TelnetBoard]);
            });

        vm.StartDiscoveryPolling(TimeSpan.FromMilliseconds(20));

        try
        {
            await secondScanDone.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await listUpdated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            vm.StopDiscoveryPolling();
        }

        initialFlagHistory.Count.Should().BeGreaterThanOrEqualTo(2);
        initialFlagHistory[0].Should().BeTrue("the initial scan shows the centered searching indicator");
        initialFlagHistory[1].Should().BeFalse("subsequent polling scans must not re-show the initial overlay");
        vm.IsInitialDiscovering.Should().BeFalse();
        vm.DiscoveredControllers.Should().Contain(TelnetBoard);
    }

    [Fact]
    public async Task Polling_PreservesManualEndpoint_WhenNewBoardsAppear()
    {
        var comm = Substitute.For<ICommunicationService>();
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        int callCount = 0;
        var secondScanDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var vm = new ConnectionViewModel(comm, discovery)
        {
            StreamType = StreamType.Tcp,
            ConnectionString = "10.0.0.99:8887",
        };

        var listUpdated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        vm.DiscoveredControllers.CollectionChanged += (_, _) =>
        {
            if (vm.DiscoveredControllers.Count == 2)
                listUpdated.TrySetResult();
        };

        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                int current = Interlocked.Increment(ref callCount);
                if (current == 1)
                    return Task.FromResult<IReadOnlyList<DiscoveredController>>([]);

                secondScanDone.TrySetResult();
                return Task.FromResult<IReadOnlyList<DiscoveredController>>([TelnetBoard, TelnetBoard2]);
            });

        vm.StartDiscoveryPolling(TimeSpan.FromMilliseconds(20));

        try
        {
            await secondScanDone.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await listUpdated.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            vm.StopDiscoveryPolling();
        }

        vm.StreamType.Should().Be(StreamType.Tcp);
        vm.ConnectionString.Should().Be("10.0.0.99:8887");
        vm.DiscoveredControllers.Should().HaveCount(2);
    }

    [Fact]
    public async Task DiscoverCommand_SingleConnectableBoard_ConnectsAndClosesDialog()
    {
        var comm = Substitute.For<ICommunicationService>();
        comm.ConnectAsync(StreamType.Tcp, "192.168.0.50:23", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                comm.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([TelnetBoard]);

        var vm = new ConnectionViewModel(comm, discovery);
        bool closed = false;
        vm.OnClose = () => closed = true;

        await vm.DiscoverCommand.ExecuteAsync(null);

        vm.IsConnected.Should().BeTrue();
        closed.Should().BeTrue();
        vm.SelectedDiscoveredController.Should().Be(TelnetBoard);
        await comm.Received(1).ConnectAsync(StreamType.Tcp, "192.168.0.50:23", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DiscoverCommand_SingleHttpOnlyBoard_DoesNotConnect()
    {
        var comm = Substitute.For<ICommunicationService>();
        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns([HttpOnlyBoard]);

        var vm = new ConnectionViewModel(comm, discovery);
        await vm.DiscoverCommand.ExecuteAsync(null);

        vm.IsConnected.Should().BeFalse();
        vm.DiscoveredControllers.Should().ContainSingle().Which.Should().Be(HttpOnlyBoard);
        await comm.DidNotReceiveWithAnyArgs().ConnectAsync(default, default!, default);
    }

    [Fact]
    public async Task Polling_SingleBoardFailure_AttemptsAutoConnectOnlyOncePerSession()
    {
        var comm = Substitute.For<ICommunicationService>();
        comm.LastError.Returns("Connection refused");

        var discovery = Substitute.For<IGrblHalDiscoveryService>();
        int callCount = 0;
        var secondScanDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        discovery.DiscoverAsync(Arg.Any<TimeSpan?>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                if (Interlocked.Increment(ref callCount) >= 2)
                    secondScanDone.TrySetResult();

                return Task.FromResult<IReadOnlyList<DiscoveredController>>([TelnetBoard]);
            });

        var vm = new ConnectionViewModel(comm, discovery);
        vm.StartDiscoveryPolling(TimeSpan.FromMilliseconds(20));

        try
        {
            await secondScanDone.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally
        {
            vm.StopDiscoveryPolling();
        }

        vm.IsConnected.Should().BeFalse();
        await comm.Received(1).ConnectAsync(StreamType.Tcp, "192.168.0.50:23", Arg.Any<CancellationToken>());
    }
}
