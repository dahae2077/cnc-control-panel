/*
 * GrblStateParserTests.cs - part of ioSender Core test library
 *
 * v0.02 / 2026-10-09
 */

using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Grbl;

public class GrblStateParserTests
{
    [Fact]
    public void ParseStatus_IdleState_ReturnsIdle()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:1.000,2.000,3.000|Bf:15,128|FS:0,0>");

        result.State.Should().Be(ControllerStatus.Idle);
        result.IsMachinePosition.Should().BeTrue();
        result.PlanBufferAvailable.Should().Be(15);
    }

    [Fact]
    public void ParseStatus_RunState_ReturnsRun()
    {
        var result = GrblStateParser.ParseStatus("<Run|MPos:10.0,20.0,0.0|FS:500,1000|Ov:100,100,100>");

        result.State.Should().Be(ControllerStatus.Run);
        result.FeedRate.Should().Be(500);
        result.SpindleRPM.Should().Be(1000);
    }

    [Fact]
    public void ParseStatus_AlarmState_ReturnsAlarm()
    {
        var result = GrblStateParser.ParseStatus("<Alarm|MPos:0,0,0>");

        result.State.Should().Be(ControllerStatus.Alarm);
    }

    [Fact]
    public void ParseStatus_WithWCO_ExtractsWorkOffset()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|WCO:10.0,20.0,30.0>");

        result.HasWorkCoordinateOffset.Should().BeTrue();
    }

    [Fact]
    public void ComputedWorkPosition_MachineReport_SubtractsWorkOffset()
    {
        // Grbl reports WCO so that MPos = WPos + WCO, therefore
        // WPos = MPos - WCO. Legacy GrblViewModel does the same
        // (Position.Set(MachinePosition - WorkPositionOffset)).
        var report = GrblStateParser.ParseStatus("<Idle|MPos:10.000,20.000,30.000|WCO:1.000,2.000,3.000>");

        report.IsMachinePosition.Should().BeTrue();
        report.HasWorkCoordinateOffset.Should().BeTrue();

        var work = report.ComputedWorkPosition;
        work.X.Should().Be(9.0);
        work.Y.Should().Be(18.0);
        work.Z.Should().Be(27.0);
    }

    [Fact]
    public void ComputedWorkPosition_MachineReportWithoutOffset_ReturnsMachinePosition()
    {
        var report = GrblStateParser.ParseStatus("<Idle|MPos:4.000,5.000,6.000>");

        var work = report.ComputedWorkPosition;
        work.X.Should().Be(4.0);
        work.Y.Should().Be(5.0);
        work.Z.Should().Be(6.0);
    }

    [Fact]
    public void ComputedWorkPosition_WorkReport_ReturnsWorkPosition()
    {
        var report = GrblStateParser.ParseStatus("<Idle|WPos:1.000,2.000,3.000>");

        report.IsMachinePosition.Should().BeFalse();

        var work = report.ComputedWorkPosition;
        work.X.Should().Be(1.0);
        work.Y.Should().Be(2.0);
        work.Z.Should().Be(3.0);
    }

    [Fact]
    public void ParseStatus_MalformedAutoReportInterval_DoesNotThrow()
    {
        // The "AR:" field comes from the controller; a non-numeric value must not
        // abort status parsing.
        var report = GrblStateParser.ParseStatus("<Idle|AR:abc>");

        report.AutoReportingEnabled.Should().BeTrue();
        report.AutoReportInterval.Should().Be(0);
    }

    [Fact]
    public void ParseStatus_AutoReportInterval_IsParsed()
    {
        var report = GrblStateParser.ParseStatus("<Idle|AR:250>");

        report.AutoReportInterval.Should().Be(250);
    }

    [Fact]
    public void ParseStatus_HomedAxesMask_IsReadAsHomed()
    {
        // The H field is a bitmask of the homed axes (agent/specs/grblhal-protocol.md), not a single
        // flag. A machine that homed X, Y and Z reports 'H:7,0', which the old 'hs[0] == "1"' test
        // read as "not homed" — so the app showed Unknown for a machine that knows where it is.
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|H:7,0>");

        result.HomedState.Should().Be(HomedState.Homed);
        result.HomedAxes.Should().Be(7);
    }

    [Fact]
    public void ParseStatus_SingleHomedAxis_IsHomed()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|H:1,0>");

        result.HomedState.Should().Be(HomedState.Homed);
        result.HomedAxes.Should().Be(1);
    }

    [Fact]
    public void ParseStatus_PartialHomedMask_KeepsEveryAxis()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|H:5,2>");

        result.HomedAxes.Should().Be(5, "X and Z are homed");
    }

    [Fact]
    public void ParseStatus_NothingHomed_IsUnknown()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|H:0,0>");

        result.HomedAxes.Should().Be(0);
        result.HomedState.Should().Be(HomedState.Unknown);
    }

    [Fact]
    public void ParseStatus_WithoutHField_LeavesHomingUnknown()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0>");

        result.HomedAxes.Should().Be(0);
        result.HomedState.Should().Be(HomedState.Unknown);
    }

    [Fact]
    public void ParseStatus_ToolNumber_IsReadFromTheReport()
    {
        // T: carries the tool the controller has loaded, and nothing used to read it into the
        // machine model — every program asking for the tool number heard 0.
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|T:3>");

        result.ToolNumber.Should().Be(3);
    }

    [Fact]
    public void ParseStatus_ToolZero_IsNoTool()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|T:0>");

        result.ToolNumber.Should().Be(0, "T0 unloads the tool");
    }

    [Fact]
    public void ParseStatus_ToolCode_IsReadFromTheReport()
    {
        // T: carries the name as well as the number — grblHAL lets a tool be named — and
        // #<_selected_tool> is the parameter a program asks that code with.
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|T:probe>");

        result.ToolCode.Should().Be("probe");
    }

    [Fact]
    public void ParseStatus_ToolZero_ReportsNoCode()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|T:0>");

        result.ToolCode.Should().BeEmpty("T0 unloads the tool");
    }

    [Fact]
    public void ParseAlarmCode_Alarm1_Returns1()
    {
        var result = GrblStateParser.ParseAlarmCode("ALARM:1");

        result.Should().Be(1);
    }

    [Fact]
    public void ParseErrorCode_Error20_Returns20()
    {
        var result = GrblStateParser.ParseErrorCode("error:20");

        result.Should().Be(20);
    }
}
