using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.ViewModels;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Tests for OffsetViewModel: coordinate system selection, offset editing,
/// live work-position mirroring, and the Select/Cancel/SetToCurrent commands.
/// </summary>
public class OffsetViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly OffsetViewModel _vm;

    public OffsetViewModelTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(new MockCommunicationStream())
            .AddSingleton<IGrblProtocol, GrblProtocol>()
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<OffsetViewModel>()
            .BuildServiceProvider();

        _vm = _services.GetRequiredService<OffsetViewModel>();
    }

    [Fact]
    public void OffsetViewModel_DefaultSelection_IsG54WithDisplayName()
    {
        _vm.SelectedCoordinateSystem.Should().Be("G54");
        _vm.SelectedOffsetName.Should().Be("G54 — 작업 좌표계 1");
    }

    [Fact]
    public void SelectOffsetCommand_ChangesSelectionAndDisplayName()
    {
        _vm.SelectOffsetCommand.Execute("G59");

        _vm.SelectedCoordinateSystem.Should().Be("G59");
        _vm.SelectedOffsetName.Should().Be("G59 — 작업 좌표계 6");
    }

    [Fact]
    public void SelectOffsetCommand_IgnoresUnknownCode()
    {
        _vm.SelectOffsetCommand.Execute("G99");

        _vm.SelectedCoordinateSystem.Should().Be("G54");
    }

    [Fact]
    public void SelectOffsetCommand_AcceptsNullParameter()
    {
        _vm.SelectOffsetCommand.Execute(null);

        _vm.SelectedCoordinateSystem.Should().Be("G54");
    }

    [Fact]
    public void SetToCurrentCommand_CopiesLivePositionIntoOffsetFields()
    {
        _vm.CurrentX = 1.25;
        _vm.CurrentY = -2.5;
        _vm.CurrentZ = 3.75;
        _vm.CurrentA = 4.5;

        _vm.SetToCurrentCommand.Execute(null);

        _vm.OffsetX.Should().Be(1.25);
        _vm.OffsetY.Should().Be(-2.5);
        _vm.OffsetZ.Should().Be(3.75);
        _vm.OffsetA.Should().Be(4.5);
    }

    [Fact]
    public void CancelOffsetCommand_RestoresCachedValues()
    {
        _vm.OffsetX = 99.0;
        _vm.OffsetA = 99.0;

        _vm.CancelOffsetCommand.Execute(null);

        _vm.OffsetX.Should().Be(0.0);
        _vm.OffsetA.Should().Be(0.0);
        _vm.StatusMessage.Should().Contain("G54");
    }

    [Fact]
    public void OnStatusReportReceived_MirrorsWorkPosition()
    {
        _vm.OnStatusReportReceived(new GrblStateReport
        {
            State = GrblStates.Idle,
            WorkPosition = new Point6D { X = 10, Y = 20, Z = 30, A = 40 },
        });

        _vm.CurrentX.Should().Be(10);
        _vm.CurrentY.Should().Be(20);
        _vm.CurrentZ.Should().Be(30);
        _vm.CurrentA.Should().Be(40);
    }

    [Fact]
    public void OnStatusReportReceived_ThenSetToCurrent_ProducesReportedValues()
    {
        _vm.OnStatusReportReceived(new GrblStateReport
        {
            State = GrblStates.Idle,
            WorkPosition = new Point6D { X = 1, Y = 2, Z = 3, A = 4 },
        });

        _vm.SetToCurrentCommand.Execute(null);

        _vm.OffsetX.Should().Be(1);
        _vm.OffsetY.Should().Be(2);
        _vm.OffsetZ.Should().Be(3);
        _vm.OffsetA.Should().Be(4);
    }

    [Fact]
    public void SwitchingCoordinateSystems_ResetsEditedValuesToCache()
    {
        _vm.SelectOffsetCommand.Execute("G55");
        _vm.OffsetX = 42.0;

        _vm.SelectOffsetCommand.Execute("G56");

        _vm.OffsetX.Should().Be(0.0);
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}