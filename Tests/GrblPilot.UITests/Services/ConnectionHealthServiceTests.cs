using GrblPilot.App.Services;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;

namespace GrblPilot.UITests.Services;

public class ConnectionHealthServiceTests
{
    [Fact]
    public async Task SleepPrevention_UsesSingleThread_AndRestoresOnDisableAndDispose()
    {
        var calls = new List<(int ThreadId, WindowsSleepPreventionService.ExecutionState Flags)>();
        var gate = new object();

        using (var svc = new WindowsSleepPreventionService(setter: flags =>
        {
            lock (gate) calls.Add((Environment.CurrentManagedThreadId, flags));
            return flags;
        }))
        {
            svc.SetPreventSleep(true);
            await WaitUntilAsync(() => svc.IsActive);

            svc.SetPreventSleep(false);
            await WaitUntilAsync(() => !svc.IsActive);

            svc.SetPreventSleep(true);
            await WaitUntilAsync(() => svc.IsActive);
        }

        lock (gate)
        {
            calls.Should().HaveCountGreaterThanOrEqualTo(4);
            calls.Select(c => c.ThreadId).Distinct().Should().HaveCount(1,
                "SetThreadExecutionState is per-thread and must stay on one worker thread");
            calls[0].Flags.Should().Be(
                WindowsSleepPreventionService.ExecutionState.Continuous |
                WindowsSleepPreventionService.ExecutionState.SystemRequired);
            calls[^1].Flags.Should().Be(WindowsSleepPreventionService.ExecutionState.Continuous);
        }
    }

    [Fact]
    public async Task SleepPrevention_FollowsConnectionLifecycle()
    {
        var comms = Substitute.For<ICommunicationService>();
        var controller = Substitute.For<IControllerProtocol>();
        var sleep = Substitute.For<ISleepPreventionService>();

        using var service = new ConnectionHealthService(comms, controller, sleep);

        comms.Connected += Raise.Event();
        sleep.Received(1).SetPreventSleep(true);

        comms.Disconnected += Raise.Event();
        sleep.Received(1).SetPreventSleep(false);

        await Task.CompletedTask;
    }

    [Fact]
    public async Task HeartbeatTimeout_ReportsConnectionLost()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);

        var comms = Substitute.For<ICommunicationService>();
        comms.ActiveStream.Returns(stream);
        var reported = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        comms.ReportConnectionLostAsync(Arg.Any<string>())
            .Returns(ci =>
            {
                reported.TrySetResult(ci.Arg<string>());
                return Task.CompletedTask;
            });

        var controller = Substitute.For<IControllerProtocol>();
        var sleep = Substitute.For<ISleepPreventionService>();
        var options = new ConnectionHealthOptions
        {
            TimeoutSeconds = 3,
            CheckIntervalMs = 150,
            AutoReconnectOnIdle = false,
        };

        using var service = new ConnectionHealthService(comms, controller, sleep, options);
        comms.Connected += Raise.Event();

        await service.StartAsync(CancellationToken.None);
        try
        {
            string reason = await reported.Task.WaitAsync(TimeSpan.FromSeconds(6));
            reason.Should().Contain("Heartbeat timeout");
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task IdleDisconnect_AutoReconnects_AndResyncsStatus()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);

        var comms = Substitute.For<ICommunicationService>();
        comms.LastStreamType.Returns(StreamType.Tcp);
        comms.LastConnectionString.Returns("192.168.0.30:8887");
        comms.ActiveStream.Returns((ICommunicationStream?)null);
        comms.ConnectAsync(StreamType.Tcp, "192.168.0.30:8887", Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                comms.ActiveStream.Returns(stream);
                comms.Connected += Raise.Event();
                return Task.CompletedTask;
            });

        var controller = Substitute.For<IControllerProtocol>();
        var sleep = Substitute.For<ISleepPreventionService>();
        var diagnostics = Substitute.For<IDiagnosticsService>();
        var options = new ConnectionHealthOptions
        {
            AutoReconnectOnIdle = true,
            MaxAutoReconnectAttempts = 2,
            ReconnectBaseDelayMs = 200,
        };

        using var service = new ConnectionHealthService(
            comms, controller, sleep, options, diagnostics: diagnostics);

        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            controller, new ControllerState { State = ControllerStatus.Idle });

        var statusSynced = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        controller.StatusReportAsync(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                statusSynced.TrySetResult(true);
                return Task.CompletedTask;
            });

        comms.ConnectionLost += Raise.Event<EventHandler<string>>(comms, "EOF");

        bool synced = await statusSynced.Task.WaitAsync(TimeSpan.FromSeconds(5));
        synced.Should().BeTrue();
        await comms.Received(1).ConnectAsync(StreamType.Tcp, "192.168.0.30:8887", Arg.Any<CancellationToken>());
        diagnostics.Received().LogWarning(Arg.Is<string>(s => s.Contains("EOF") && s.Contains("wasActive=False")));
    }

    [Fact]
    public async Task RunDisconnect_DoesNotAutoReconnect_AndShowsSafetyAlert()
    {
        var comms = Substitute.For<ICommunicationService>();
        comms.LastStreamType.Returns(StreamType.Tcp);
        comms.LastConnectionString.Returns("192.168.0.30:8887");

        var controller = Substitute.For<IControllerProtocol>();
        var sleep = Substitute.For<ISleepPreventionService>();
        var jobRunner = Substitute.For<IJobRunner>();
        jobRunner.State.Returns(JobState.Running);
        using var watchdog = new LinkWatchdog(controller);
        int linkLostRaised = 0;
        watchdog.LinkLost += (_, _) => Interlocked.Increment(ref linkLostRaised);

        var options = new ConnectionHealthOptions
        {
            AutoReconnectOnIdle = true,
            ReconnectBaseDelayMs = 200,
        };

        using var service = new ConnectionHealthService(
            comms, controller, sleep, options, jobRunner: jobRunner, watchdog: watchdog);

        controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            controller, new ControllerState { State = ControllerStatus.Run });

        comms.ConnectionLost += Raise.Event<EventHandler<string>>(comms, "Socket read error");

        await Task.Delay(500);

        service.Current.HasAlert.Should().BeTrue();
        service.Current.IsRunDisconnect.Should().BeTrue();
        service.Current.IsReconnecting.Should().BeFalse();
        service.Current.CanReconnect.Should().BeTrue();
        linkLostRaised.Should().Be(1, "active run must abort immediately on transport loss");
        await comms.DidNotReceive().ConnectAsync(Arg.Any<StreamType>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public void RepeatedDisconnects_ShowPowerSavingGuidance()
    {
        var comms = Substitute.For<ICommunicationService>();
        comms.LastStreamType.Returns(StreamType.Tcp);
        comms.LastConnectionString.Returns("192.168.0.30:8887");

        var controller = Substitute.For<IControllerProtocol>();
        var sleep = Substitute.For<ISleepPreventionService>();
        var now = new DateTimeOffset(2027, 1, 1, 15, 0, 0, TimeSpan.FromHours(9));
        var options = new ConnectionHealthOptions
        {
            AutoReconnectOnIdle = false,
            RepeatedDisconnectThreshold = 2,
            RepeatedDisconnectWindowMinutes = 30,
        };

        using var service = new ConnectionHealthService(
            comms, controller, sleep, options, clock: () => now);

        comms.ConnectionLost += Raise.Event<EventHandler<string>>(comms, "Timeout 1");
        service.Current.ShowPowerSavingGuidance.Should().BeFalse();

        now = now.AddMinutes(10);
        comms.ConnectionLost += Raise.Event<EventHandler<string>>(comms, "Timeout 2");

        service.Current.ShowPowerSavingGuidance.Should().BeTrue();
        service.Current.RecentDisconnectCount.Should().Be(2);
        service.Current.GuidanceMessage.Should().Be(ConnectionHealthService.PowerSavingGuidanceText);
    }

    [Fact]
    public async Task DisableNicPowerSavingCommand_UpdatesBannerMessage()
    {
        var comms = Substitute.For<ICommunicationService>();
        var nic = Substitute.For<INicPowerManagementService>();
        nic.DisablePowerSavingAsync("192.168.0.30", Arg.Any<CancellationToken>())
            .Returns(new NicPowerDisableResult
            {
                Success = true,
                AdapterName = "Ethernet",
                Message = "Ethernet: 랜 카드 전원 관리 / EEE 절전 해제 완료",
            });

        var vm = new GrblPilot.UI.Features.Connection.ConnectionViewModel(
            comms,
            nicPowerService: nic);
        vm.StreamType = StreamType.Tcp;
        vm.ConnectionString = "192.168.0.30:8887";

        await vm.DisableNicPowerSavingCommand.ExecuteAsync(null);

        vm.HasLinkAlert.Should().BeTrue();
        vm.ShowPowerSavingGuidance.Should().BeTrue();
        vm.PowerSavingGuidanceMessage.Should().Contain("해제 완료");
        await nic.Received(1).DisablePowerSavingAsync("192.168.0.30", Arg.Any<CancellationToken>());
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, int timeoutMs = 2000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!predicate())
        {
            if (Environment.TickCount64 >= deadline)
                throw new TimeoutException("Condition was not met in time.");
            await Task.Delay(15);
        }
    }
}
