/*
 * GrblStateParserTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2026-06-19
 */

using ioSender.Core.Grbl;

namespace ioSender.Core.Tests.Grbl;

public class GrblStateParserTests
{
    [Fact]
    public void ParseStatus_IdleState_ReturnsIdle()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:1.000,2.000,3.000|Bf:15,128|FS:0,0>");

        result.State.Should().Be(GrblStates.Idle);
        result.IsMachinePosition.Should().BeTrue();
        result.PlanBufferAvailable.Should().Be(15);
    }

    [Fact]
    public void ParseStatus_RunState_ReturnsRun()
    {
        var result = GrblStateParser.ParseStatus("<Run|MPos:10.0,20.0,0.0|FS:500,1000|Ov:100,100,100>");

        result.State.Should().Be(GrblStates.Run);
        result.FeedRate.Should().Be(500);
        result.SpindleRPM.Should().Be(1000);
    }

    [Fact]
    public void ParseStatus_AlarmState_ReturnsAlarm()
    {
        var result = GrblStateParser.ParseStatus("<Alarm|MPos:0,0,0>");

        result.State.Should().Be(GrblStates.Alarm);
    }

    [Fact]
    public void ParseStatus_WithWCO_ExtractsWorkOffset()
    {
        var result = GrblStateParser.ParseStatus("<Idle|MPos:0,0,0|WCO:10.0,20.0,30.0>");

        result.HasWorkCoordinateOffset.Should().BeTrue();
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
