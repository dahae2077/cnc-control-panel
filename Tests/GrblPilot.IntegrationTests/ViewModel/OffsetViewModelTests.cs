using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.Features.Offsets;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Tests for OffsetViewModel: coordinate system selection, offset editing,
/// live work-position mirroring, and the Select/Cancel/SetToCurrent commands.
/// </summary>
/// <remarks>
/// Reading the controller's offsets (<c>$#</c>) and parsing them is the protocol's business now
/// (<c>GrblWorkOffsetParser</c>, pinned in GrblPilot.Core.Tests); these tests cover what the panel
/// does with the table it is handed.
/// </remarks>
public class OffsetViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly OffsetViewModel _vm;

    public OffsetViewModelTests()
    {
        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(new MockCommunicationStream())
            .AddSingleton<IControllerProtocol, GrblProtocol>()
            .AddSingleton<IControllerSettings>(provider => provider.GetRequiredService<IControllerProtocol>())
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<WorkOffsetSource>()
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
        _vm.OnStatusReportReceived(new ControllerState
        {
            State = ControllerStatus.Idle,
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
        _vm.OnStatusReportReceived(new ControllerState
        {
            State = ControllerStatus.Idle,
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

    [Fact]
    public void ApplyOffsets_PublishesTheWorkSystemsToTheViewer()
    {
        // The toolpath viewer needs these to place a program in the machine frame.
        _vm.ApplyOffsets(new Dictionary<string, Point6D>
        {
            ["G54"] = new() { X = 10d, Y = 20d, Z = 30d },
            ["G55"] = new() { X = -1.5d, Y = 0d, Z = 2d },
            ["G59"] = new() { X = 0d, Y = 0d, Z = -5d },
            ["G92"] = new() { X = 1d, Y = 1d, Z = 1d },
        });

        WorkOffsetSource source = _services.GetRequiredService<WorkOffsetSource>();

        source.GetOffset(1).Should().Be(new Point3D(10d, 20d, 30d));
        source.GetOffset(2).Should().Be(new Point3D(-1.5d, 0d, 2d));
        source.GetOffset(3).Should().Be(new Point3D(0d, 0d, 0d), "G56 was not reported");
        source.GetOffset(6).Should().Be(new Point3D(0d, 0d, -5d));
    }

    [Fact]
    public void ApplyOffsets_PublishesThePredefinedPositionsAndTheG92Offset()
    {
        // The same table carries the return positions and the temporary offset, and those
        // have to reach the model as well: the NGC parameters #5161/#5181/#5211 read them.
        _vm.ApplyOffsets(new Dictionary<string, Point6D>
        {
            ["G28"] = new() { X = 1d, Y = 2d, Z = 3d },
            ["G30"] = new() { X = -1d, Y = 0d, Z = 0d },
            ["G92"] = new() { X = 0.5d, Y = 0d, Z = -0.25d },
        });

        WorkOffsetSource source = _services.GetRequiredService<WorkOffsetSource>();
        IMachineState state = _services.GetRequiredService<IMachineState>();

        source.GetPredefinedPosition(1).Should().Be(new Point3D(1d, 2d, 3d));
        source.GetPredefinedPosition(2).Should().Be(new Point3D(-1d, 0d, 0d));

        state.GetG92Offset().X.Should().Be(0.5d);
        state.GetG92Offset().Z.Should().Be(-0.25d);
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
