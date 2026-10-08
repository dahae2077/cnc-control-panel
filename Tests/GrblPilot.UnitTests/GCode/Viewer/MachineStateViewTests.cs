using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Machine;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode.Viewer;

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
        // The parameter numbers #5221..#5390 index the systems: 0 is G54, 5 is G59, 8 is G59.3.
        _offsets.SetOffset(5, new Point3D(1d, 2d, 3d));   // G58

        MachineStateView view = CreateView();
        var system = view.GetCoordSystem(4);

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

        view.GetCoordSystem(1).Values[0].Should().Be(0d);
        view.GetCoordSystem(9).Values[0].Should().Be(0d, "9 is past G59.3");
        view.GetCoordSystem(0).Values[0].Should().Be(10d);
    }

    [Fact]
    public void GetCoordSystem_ReadsTheSystemsBeyondG59()
    {
        _offsets.SetOffset(7, new Point3D(1d, 2d, 3d));   // G59.1

        var system = CreateView().GetCoordSystem(6);

        system.Code.Should().Be("G59.1");
        system.Id.Should().Be(7, "the system number: G54 is 1, so G59.1 is 7");
        system.Values[0].Should().Be(1d);
    }

    [Fact]
    public void GetPredefinedPositions_ReadTheOffsetsTheControllerReported()
    {
        // G28/G30 are not coordinate systems in the # sense; the panel's $# response and the
        // NGC parameters #5161/#5181 both come through these two reads.
        _offsets.SetPredefinedPosition(1, new Point3D(1d, 2d, 3d));   // G28
        _offsets.SetPredefinedPosition(2, new Point3D(-1d, 0d, 0d));  // G30

        MachineStateView view = CreateView();

        view.GetG28Position(0).Should().Be(1d);
        view.GetG28Position(1).Should().Be(2d);
        view.GetG28Position(2).Should().Be(3d);
        view.GetG30Position(0).Should().Be(-1d);
        view.GetG30Position(42).Should().Be(0d, "an axis that does not exist");
    }

    [Fact]
    public void GetG92Offset_ReadsTheMachineModel()
    {
        _state.SetG92Offset(new Point6D { X = -1d, Y = 2d });

        MachineStateView view = CreateView();

        view.GetG92Offset(0).Should().Be(-1d);
        view.GetG92Offset(1).Should().Be(2d);
        view.G92Active.Should().BeTrue();
    }

    [Fact]
    public void ScaleFactor_DefaultsToOneForAnUnknownAxis()
    {
        CreateView().GetScaleFactor(42).Should().Be(1d);
    }

    [Fact]
    public void FeedRateAndSpindleRPM_ReadTheMachineModel()
    {
        _state.SetFeedRate(1234.5d);
        _state.SetSpindleRPM(9000d);

        MachineStateView view = CreateView();

        view.Feedrate.Should().Be(1234.5d);
        view.SpindleRPM.Should().Be(9000d);
    }

    [Fact]
    public void OverridesAndFeedHold_ReadTheMachineModel()
    {
        _state.SetOverrides(150d, 80d);
        _state.SetFeedHold(true);

        MachineStateView view = CreateView();

        view.FeedOverride.Should().Be(150d);
        view.SpindleOverride.Should().Be(80d);
        view.FeedHold.Should().BeTrue();
    }

    [Fact]
    public void NamedOverride_ThroughTheView_Evaluates()
    {
        // #<_feed_override> is resolved against the same machine model the view presents.
        _state.SetOverrides(150d, 80d);

        var evaluator = new GrblPilot.Core.Expressions.NGCExpr(CreateView());
        int pos = 0;

        evaluator.Eval("[#<_feed_override>]", ref pos, out double value)
            .Should().Be(GrblPilot.Core.Expressions.OpStatus.OK);
        value.Should().Be(150d);
    }

    [Fact]
    public void HomedState_ReadsTheMachineModel()
    {
        _state.SetHomed(GrblPilot.Core.Protocol.HomedState.Homed, 7);

        MachineStateView view = CreateView();

        view.HomedState.Should().Be(GrblPilot.Core.Protocol.HomedState.Homed);
        view.HomedAxes.Should().Be(7, "the controller reported X, Y and Z homed");
    }

    [Fact]
    public void NamedHomedState_ThroughTheView_Evaluates()
    {
        // A probing or homing macro gating on #<_homed_state> reads the machine model the view
        // presents, not a name that resolves to nothing.
        _state.SetHomed(GrblPilot.Core.Protocol.HomedState.Homed, 7);

        var evaluator = new GrblPilot.Core.Expressions.NGCExpr(CreateView());
        int pos = 0;

        evaluator.Eval("[#<_homed_state>]", ref pos, out double value)
            .Should().Be(GrblPilot.Core.Expressions.OpStatus.OK);
        value.Should().Be(1d);
    }

    [Fact]
    public void ProbeResult_ReadsTheMachineModel()
    {
        _state.SetProbeResult(new Point6D { X = 1d, Y = 2d, Z = 3d }, true);

        MachineStateView view = CreateView();

        view.GetProbePosition(0).Should().Be(1d);
        view.GetProbePosition(2).Should().Be(3d);
        view.GetProbePosition(42).Should().Be(0d, "an axis that does not exist");
        view.ProbeSucceeded.Should().BeTrue();
    }

    [Fact]
    public void NumberedProbeParameters_ThroughTheView_Evaluate()
    {
        // #5061..#5069 is the probe position and #5070 its result; a program reading them has to
        // see the probe the controller reported, not the zeroed stub they used to come from.
        _state.SetProbeResult(new Point6D { X = 1d, Y = 2d, Z = 3d }, true);

        var evaluator = new GrblPilot.Core.Expressions.NGCExpr(CreateView());

        evaluator.GetNumberedParameter(5061).Should().Be(1d);
        evaluator.GetNumberedParameter(5063).Should().Be(3d);
        evaluator.GetNumberedParameter(5070).Should().Be(1d);
    }

    [Fact]
    public void Tool_ReadsTheMachineModel()
    {
        _state.SetCurrentTool(5);

        CreateView().Tool.Should().Be(5);
    }

    [Fact]
    public void ToolNumber_ThroughTheView_Evaluates()
    {
        // The view answered 0 to #5400 and #<_current_tool> however many tools the controller
        // reported. Both read the machine model now.
        _state.SetCurrentTool(5);

        var evaluator = new GrblPilot.Core.Expressions.NGCExpr(CreateView());

        evaluator.GetNumberedParameter(5400).Should().Be(5d);
        evaluator.GetNamedParameter(GrblPilot.Core.Expressions.NamedParam.current_tool).Should().Be(5d);
    }
}
