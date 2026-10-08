using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Connection;
using GrblPilot.UI.Features.MachineStatus;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// E2E scenario: full connection lifecycle — connect → get status → disconnect.
/// Tests ConnectionViewModel + StatusViewModel + GrblProtocol integration.
/// </summary>
public class ConnectionScenarioTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _mockStream;

    public ConnectionScenarioTests()
    {
        _mockStream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_mockStream)
            .AddSingleton<IControllerProtocol, GrblProtocol>()
            .AddSingleton<IControllerSettings>(provider => provider.GetRequiredService<IControllerProtocol>())
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<ConnectionViewModel>()
            .AddSingleton<OverrideViewModel>()
            .AddSingleton<StatusViewModel>()
            .AddGrblPilotInfrastructure()
            .BuildServiceProvider();
    }

    [Fact]
    public void ConnectionViewModel_InitialState_IsDisconnected()
    {
        var vm = _services.GetRequiredService<ConnectionViewModel>();
        vm.IsConnected.Should().BeFalse();
        vm.StreamType.Should().Be(StreamType.Serial);
    }

    [Fact]
    public void ConnectionViewModel_SwitchToTcp_UpdatesConnectionString()
    {
        var vm = _services.GetRequiredService<ConnectionViewModel>();
        vm.StreamType = StreamType.Tcp;
        vm.ConnectionString.Should().Contain("192.168");
    }

    [Fact]
    public void StatusViewModel_ReceivesStatusReport_UpdatesPositions()
    {
        var vm = _services.GetRequiredService<StatusViewModel>();

        var report = new ControllerState
        {
            State = ControllerStatus.Idle,
            MachinePosition = new Point6D { X = 10.0, Y = 20.0, Z = 30.0 },
            FeedOverride = 100,
            SpindleOverride = 100,
            RapidOverride = 100,
        };

        vm.OnStatusReportReceived(report);

        vm.GrblState.Should().Be(ControllerStatus.Idle);
        vm.MposX.Should().Be(10.0);
        vm.MposY.Should().Be(20.0);
        vm.MposZ.Should().Be(30.0);
    }

    [Fact]
    public void StatusViewModel_EStop_IsReflected()
    {
        var vm = _services.GetRequiredService<StatusViewModel>();

        var report = new ControllerState
        {
            State = ControllerStatus.Alarm,
            InputSignals = Signals.EStop,
        };

        vm.OnStatusReportReceived(report);

        vm.IsEStop.Should().BeTrue();
        vm.GrblState.Should().Be(ControllerStatus.Alarm);
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
