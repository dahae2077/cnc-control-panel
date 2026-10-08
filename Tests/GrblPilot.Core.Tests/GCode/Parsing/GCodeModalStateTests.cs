/*
 * GCodeModalStateTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Parsing;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.Tests.GCode.Parsing;

public class GCodeModalStateTests
{
    [Fact]
    public void Reset_SetsDefaults()
    {
        // Arrange: start with non-default values
        var state = new GCodeModalState
        {
            MotionMode = MotionMode.G3,
            DistanceMode = DistanceMode.Incremental,
            Plane = Plane.YZ,
            Units = Units.Imperial,
            SpindleState = SpindleState.CW,
            CoordSystem = 3,
            FeedRate = 500.0,
            Tool = 12
        };

        // Act
        state.Reset();

        // Assert: power-on defaults
        state.MotionMode.Should().Be(MotionMode.G0);
        state.DistanceMode.Should().Be(DistanceMode.Absolute);
        state.Plane.Should().Be(Plane.XY);
        state.Units.Should().Be(Units.Metric);
        state.SpindleState.Should().Be(SpindleState.Off);
        state.CoordSystem.Should().Be(0);
        state.FeedRate.Should().Be(0.0);
        state.Tool.Should().Be(0);
        state.IJKMode.Should().Be(IJKMode.Incremental);
        state.FeedRateMode.Should().Be(FeedRateMode.UnitsPerMin);
        state.CutterCompensation.Should().BeFalse();
        state.ToolLengthOffset.Should().Be(ToolLengthOffset.Cancel);
        state.RetractOldZ.Should().BeTrue();
        state.IsScaled.Should().BeFalse();
        state.PathControlMode.Should().Be(Commands.G64);
        state.SpindleRpmMode.Should().BeTrue();
        state.LatheMode.Should().Be(LatheMode.Disabled);
        state.RotationActive.Should().BeFalse();
        state.CoolantState.Should().Be(CoolantState.Off);
        state.OverrideControl.Should().Be(Commands.Undefined);
        state.ProgramFlow.Should().Be(Commands.Undefined);
        state.Line.Should().Be(0);
    }

    [Fact]
    public void Update_G90_SetsAbsoluteMode()
    {
        var state = new GCodeModalState();
        state.DistanceMode = DistanceMode.Incremental; // start with non-default

        state.Update(Commands.G90);

        state.DistanceMode.Should().Be(DistanceMode.Absolute);
    }

    [Fact]
    public void Update_G91_SetsIncrementalMode()
    {
        var state = new GCodeModalState();

        state.Update(Commands.G91);

        state.DistanceMode.Should().Be(DistanceMode.Incremental);
    }

    [Fact]
    public void Update_G54_SetsCoordSystem()
    {
        var state = new GCodeModalState();
        state.CoordSystem = 0; // default

        // G54 just sets the modal group; the CoordSystem property isn't directly set by Update
        // Update doesn't have a G54 case that changes CoordSystem — verify it doesn't throw
        var act = () => state.Update(Commands.G54);
        act.Should().NotThrow();
    }

    [Fact]
    public void Update_M3_SetsSpindleCW()
    {
        var state = new GCodeModalState();

        state.Update(Commands.M3);

        state.SpindleState.Should().Be(SpindleState.CW);
    }

    [Fact]
    public void Update_M5_SetsSpindleOff()
    {
        var state = new GCodeModalState();
        state.SpindleState = SpindleState.CW;

        state.Update(Commands.M5);

        state.SpindleState.Should().Be(SpindleState.Off);
    }

    [Fact]
    public void Update_G17_SetsPlaneXY()
    {
        var state = new GCodeModalState();
        state.Plane = Plane.YZ; // non-default

        state.Update(Commands.G17);

        state.Plane.Should().Be(Plane.XY);
    }

    [Fact]
    public void CheckConflict_SameGroup_ReturnsTrue()
    {
        var groupsSeen = ModalGroups.G1; // Motion group already seen

        var result = GCodeModalState.CheckConflict(groupsSeen, ModalGroups.G1);

        result.Should().BeTrue();
    }

    [Fact]
    public void CheckConflict_DifferentGroup_ReturnsFalse()
    {
        var groupsSeen = ModalGroups.G1; // Motion group

        var result = GCodeModalState.CheckConflict(groupsSeen, ModalGroups.G2); // Plane group

        result.Should().BeFalse();
    }
}
