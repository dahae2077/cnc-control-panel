using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Features.Mdi;
using NSubstitute;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.Scenarios;

/// <summary>
/// Full E2E scenarios simulating Grbl controller responses.
/// Tests the complete data flow: raw status → parsing → ViewModel update.
/// </summary>
public class GrblResponseParsingTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _mockStream;
    private readonly StatusViewModel _statusVm;
    private readonly JogViewModel _jogVm;
    private readonly MDIViewModel _mdiVm;

    public GrblResponseParsingTests()
    {
        _mockStream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_mockStream)
            .AddSingleton<IControllerProtocol, GrblProtocol>()
            .AddSingleton<IControllerSettings>(provider => provider.GetRequiredService<IControllerProtocol>())
            .AddSingleton<IMachineState, MachineState>()
            // The jog panel reads the controller's axis list when a link comes up. These scenarios
            // drive status reports directly, so the service is a stand-in that never connects.
            .AddSingleton(Substitute.For<Infrastructure.ICommunicationService>())
            .AddSingleton<OverrideViewModel>()
            .AddSingleton<StatusViewModel>()
            .AddSingleton<JogViewModel>()
            .AddSingleton<MDIViewModel>()
            .BuildServiceProvider();

        _statusVm = _services.GetRequiredService<StatusViewModel>();
        _jogVm = _services.GetRequiredService<JogViewModel>();
        _mdiVm = _services.GetRequiredService<MDIViewModel>();
    }

    [Fact]
    public void ParseIdleStatus_UpdatesControllerState()
    {
        var report = new ControllerState
        {
            State = ControllerStatus.Idle,
            MachinePosition = new Point6D { X = 0, Y = 0, Z = 0 },
            WorkPosition = new Point6D { X = 10, Y = 20, Z = 30 },
        };

        _statusVm.OnStatusReportReceived(report);

        _statusVm.GrblState.Should().Be(ControllerStatus.Idle);
    }

    [Fact]
    public void ParseRunningStatus_WithPositions_UpdatesAllAxes()
    {
        var report = new ControllerState
        {
            State = ControllerStatus.Run,
            MachinePosition = new Point6D { X = 1.0, Y = 2.0, Z = -3.5 },
            FeedRate = 500,
            SpindleRPM = 12000,
            FeedOverride = 80,
            SpindleOverride = 110,
            RapidOverride = 50,
            PlanBufferAvailable = 28,
            RxBufferAvailable = 120,
        };

        _statusVm.OnStatusReportReceived(report);

        _statusVm.GrblState.Should().Be(ControllerStatus.Run);
        _statusVm.MposX.Should().Be(1.0);
        _statusVm.MposY.Should().Be(2.0);
        _statusVm.MposZ.Should().Be(-3.5);
        _statusVm.Overrides.FeedRate.Should().Be(500);
        _statusVm.SpindleRPM.Should().Be(12000);
        _statusVm.Overrides.FeedOverride.Should().Be(80);
        _statusVm.Overrides.SpindleOverride.Should().Be(110);
        _statusVm.Overrides.RapidOverride.Should().Be(50);
        _statusVm.PlanBufferAvailable.Should().Be(28);
        _statusVm.RxBufferAvailable.Should().Be(120);
    }

    [Fact]
    public void ParseRunningStatus_RaisesPropertyChanged_ForEveryValueTheStatusPanelBinds()
    {
        var changed = new List<string?>();
        _statusVm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _statusVm.OnStatusReportReceived(new ControllerState
        {
            State = ControllerStatus.Run,
            MachinePosition = new Point6D { X = 1.0, Y = 2.0, Z = -3.5, A = 4.0 },
            WorkPosition = new Point6D { X = 5.0, Y = 6.0, Z = 7.0 },
            FeedRate = 500,
            SpindleRPM = 12000,
            FeedOverride = 80,
            SpindleOverride = 110,
            RapidOverride = 50,
        });

        // Every value the DRO and the status bar bind must be announced. A silent field assignment
        // leaves the panel showing the last value it was told about: the machine runs and the
        // display never moves, which reads as a hung application.
        changed
            .Should().Contain(nameof(StatusViewModel.GrblState))
            .And.Contain(nameof(StatusViewModel.MposX))
            .And.Contain(nameof(StatusViewModel.MposY))
            .And.Contain(nameof(StatusViewModel.MposZ))
            .And.Contain(nameof(StatusViewModel.MposA))
            .And.Contain(nameof(StatusViewModel.PosX))
            .And.Contain(nameof(StatusViewModel.PosZ))
            .And.Contain(nameof(StatusViewModel.SpindleRPM));
    }

    [Fact]
    public void ParseRunningStatus_RaisesPropertyChanged_ForEveryAxisLimitFlag()
    {
        var changed = new List<string?>();
        _statusVm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _statusVm.OnStatusReportReceived(new ControllerState
        {
            State = ControllerStatus.Run,
            InputSignals = Signals.LimitX | Signals.LimitY | Signals.LimitZ,
        });

        changed
            .Should().Contain(nameof(StatusViewModel.IsLimitX))
            .And.Contain(nameof(StatusViewModel.IsLimitY))
            .And.Contain(nameof(StatusViewModel.IsLimitZ));
    }

    [Fact]
    public void ParseAlarmWithEStop_SetsAlarmAndEStop()
    {
        var report = new ControllerState
        {
            State = ControllerStatus.Alarm,
            InputSignals = Signals.EStop,
        };

        _statusVm.OnStatusReportReceived(report);

        _statusVm.GrblState.Should().Be(ControllerStatus.Alarm);
        _statusVm.IsEStop.Should().BeTrue();
    }

    [Fact]
    public void ParseHoldState_WithSignals_ReflectsAll()
    {
        var report = new ControllerState
        {
            State = ControllerStatus.Hold,
            InputSignals = Signals.Hold | Signals.CycleStart,
        };

        _statusVm.OnStatusReportReceived(report);

        _statusVm.IsHold.Should().BeTrue();
        _statusVm.IsCycleStart.Should().BeTrue();
    }

    [Fact]
    public void ParseAccessoryState_MistAndFlood()
    {
        var report = new ControllerState
        {
            State = ControllerStatus.Idle,
            Mist = true,
            Flood = true,
            SpindleState = 'S', // CW
        };

        _statusVm.OnStatusReportReceived(report);

        _statusVm.IsMist.Should().BeTrue();
        _statusVm.IsFlood.Should().BeTrue();
        _statusVm.SpindleDirection.Should().Be('S');
    }

    [Fact]
    public void ParseDoorState_SetsSafetyDoor()
    {
        var report = new ControllerState
        {
            State = ControllerStatus.Door,
            InputSignals = Signals.SafetyDoor,
        };

        _statusVm.OnStatusReportReceived(report);

        _statusVm.IsSafetyDoor.Should().BeTrue();
    }

    [Fact]
    public void FullScenario_IdleToRunToHold_StateTransitions()
    {
        // Idle → Run
        _statusVm.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Idle });
        _statusVm.GrblState.Should().Be(ControllerStatus.Idle);

        // → Run
        _statusVm.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Run });
        _statusVm.GrblState.Should().Be(ControllerStatus.Run);

        // → Hold (feed hold)
        _statusVm.OnStatusReportReceived(new ControllerState
        {
            State = ControllerStatus.Hold,
            InputSignals = Signals.Hold,
        });
        _statusVm.GrblState.Should().Be(ControllerStatus.Hold);
        _statusVm.IsHold.Should().BeTrue();

        // → Idle (resume completed)
        _statusVm.OnStatusReportReceived(new ControllerState { State = ControllerStatus.Idle });
        _statusVm.GrblState.Should().Be(ControllerStatus.Idle);
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
