using GrblPilot.Wpf.App.Services;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;

namespace GrblPilot.UITests.Services;

/// <summary>
/// The DRO, signals and buffer readouts only update when a status report arrives.
/// Nothing used to request one periodically — the readings stayed frozen until the user
/// pressed refresh (docs/avalonia-app-review.md (Avalonia 헤드 시절의 평가 — 결함 D-3), finding D-3).
/// </summary>
public class StatusPollingServiceTests
{
    private static (StatusPollingService Service, IControllerProtocol Controller) CreateConnected()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);

        var comms = Substitute.For<ICommunicationService>();
        comms.ActiveStream.Returns(stream);

        var controller = Substitute.For<IControllerProtocol>();
        return (new StatusPollingService(controller, comms), controller);
    }

    [Fact]
    public async Task Polls_Status_While_Connected()
    {
        var (service, controller) = CreateConnected();

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(StatusPollingService.Interval * 3);
        await service.StopAsync(CancellationToken.None);

        await controller.Received().StatusReportAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Does_Not_Poll_While_Disconnected()
    {
        var comms = Substitute.For<ICommunicationService>();
        comms.ActiveStream.Returns((ICommunicationStream?)null);
        var controller = Substitute.For<IControllerProtocol>();
        var service = new StatusPollingService(controller, comms);

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(StatusPollingService.Interval * 3);
        await service.StopAsync(CancellationToken.None);

        await controller.DidNotReceive().StatusReportAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Continues_Polling_After_A_Failed_Request()
    {
        var (service, controller) = CreateConnected();
        int calls = 0;
        controller.StatusReportAsync(Arg.Any<CancellationToken>())
            .Returns(_ => Interlocked.Increment(ref calls) == 1
                ? Task.FromException(new InvalidOperationException("port closed"))
                : Task.CompletedTask);

        await service.StartAsync(CancellationToken.None);
        await Task.Delay(StatusPollingService.Interval * 4);
        await service.StopAsync(CancellationToken.None);

        calls.Should().BeGreaterThan(1, "a single failure must not end the polling loop");
    }

    /// <summary>
    /// The DRO's numbers travel over exactly one polling interval: a report re-aims the display and it
    /// arrives as the next report lands. The two are therefore one decision, not two — change the
    /// poll rate and the display would either stand still waiting for reports or lag more than one
    /// report behind the machine. Pinned here because only this project sees both.
    /// </summary>
    [Fact]
    public void TheDroTravelsOverExactlyOnePollingInterval()
    {
        UI.Features.MachineStatus.DroViewModel.TravelMilliseconds.Should().Be(
            (int)StatusPollingService.Interval.TotalMilliseconds,
            "the DRO moves between two reports, so its travel is the report interval");
    }
}
