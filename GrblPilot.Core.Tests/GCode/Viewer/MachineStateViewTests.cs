using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Machine;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// Pins what the NGC expression evaluator sees: <c>#5001</c> (machine position) comes from the
/// machine model, and <c>#5221</c>-style coordinate system reads come from the offsets the
/// controller reported, not just the active one.
/// </summary>
public class MachineStateViewTests
{
    private readonly MachineState _state = new();
    private readonly WorkOffsetSource _offsets = new();

    private MachineStateView CreateView() => new(_state, _offsets);

    [Fact]
    public void GetPosition_ReadsTheMachineModel()
    {
        _state.SetMachinePosition(new Point6D { X = 7d, Y = 8d, Z = 9d });

        MachineStateView view = CreateView();

        view.GetPosition(0).Should().Be(7d);
        view.GetPosition(1).Should().Be(8d);
        view.GetPosition(2).Should().Be(9d);
    }

    [Fact]
    public void GetPosition_ForAnUnknownAxis_IsZero()
    {
        _state.SetMachinePosition(new Point6D { X = 7d });

        CreateView().GetPosition(42).Should().Be(0d);
    }

    [Fact]
    public void CoordSystem_ReportsTheActiveSystemAsNgcNumbersIt()
    {
        _state.SetActiveCoordinateSystem(new CoordinateSystem { Id = 57, Code = "G57" });

        CreateView().CoordSystem.Should().Be(4, "G54 is 1, so G57 is 4");
    }

    [Fact]
    public void GetCoordSystem_ReadsTheOffsetsTheControllerReported()
    {
        _offsets.SetOffset(5, new Point3D(1d, 2d, 3d));   // G58

        MachineStateView view = CreateView();
        var system = view.GetCoordSystem(58);

        system.Code.Should().Be("G58");
        system.Values[0].Should().Be(1d);
        system.Values[1].Should().Be(2d);
        system.Values[2].Should().Be(3d);
    }

    [Fact]
    public void GetCoordSystem_ForASystemThatWasNotReported_IsZero()
    {
        _offsets.SetOffset(1, new Point3D(10d, 0d, 0d));   // only G54

        MachineStateView view = CreateView();

        view.GetCoordSystem(55).Values[0].Should().Be(0d);
        view.GetCoordSystem(1).Values[0].Should().Be(0d, "G28 is not published yet");
        view.GetCoordSystem(54).Values[0].Should().Be(10d);
    }

    [Fact]
    public void ScaleFactor_DefaultsToOneForAnUnknownAxis()
    {
        CreateView().GetScaleFactor(42).Should().Be(1d);
    }
}
