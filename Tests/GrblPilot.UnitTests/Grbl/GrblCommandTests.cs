/*
 * GrblCommandTests.cs - part of ioSender Core test library
 *
 * The command construction that used to live in the ViewModels: what a jog, a work zero, a spindle
 * word and an override difference turn into on Grbl's wire.
 *
 * v0.01 / 2026-10-09
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Grbl;

public class GrblCommandTests
{
    private static (GrblProtocol Protocol, ICommunicationStream Stream) Create()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);
        return (new GrblProtocol(stream), stream);
    }

    // ── Motion ──────────────────────────────────────────

    [Fact]
    public async Task Jog_BuildsTheRelativeJogLine()
    {
        var (protocol, stream) = Create();

        await protocol.JogAsync(new JogCommand('X', 10d, 1000d));

        stream.Received(1).WriteCommand("$J=G91 X10.000 F1000");
        protocol.Dispose();
    }

    [Fact]
    public async Task Jog_WithANegativeDistance_CarriesTheMinusSign()
    {
        var (protocol, stream) = Create();

        await protocol.JogAsync(new JogCommand('Z', -10d, 500d));

        stream.Received(1).WriteCommand("$J=G91 Z-10.000 F500");
        protocol.Dispose();
    }

    [Fact]
    public async Task SetWorkZero_ZeroesTheActiveSystemForEachAxis()
    {
        var (protocol, stream) = Create();

        await protocol.SetWorkZeroAsync(AxisFlags.X | AxisFlags.Z);

        stream.Received(1).WriteCommand("G10 L20 P0 X0 Z0");
        protocol.Dispose();
    }

    [Fact]
    public async Task SetWorkZero_WithNoAxis_SendsNothing()
    {
        var (protocol, stream) = Create();

        await protocol.SetWorkZeroAsync(AxisFlags.None);

        stream.DidNotReceive().WriteCommand(Arg.Any<string>());
        protocol.Dispose();
    }

    // ── Spindle / coolant ───────────────────────────────

    [Fact]
    public async Task SetSpindleSpeed_WritesTheModalSpeedWord()
    {
        var (protocol, stream) = Create();

        await protocol.SetSpindleSpeedAsync(6000);

        stream.Received(1).WriteCommand("S6000");
        protocol.Dispose();
    }

    [Theory]
    [InlineData(SpindleDirection.Off, "M5")]
    [InlineData(SpindleDirection.Clockwise, "M3")]
    [InlineData(SpindleDirection.CounterClockwise, "M4")]
    public async Task SetSpindle_WritesTheDirectionWord(SpindleDirection direction, string expected)
    {
        var (protocol, stream) = Create();

        await protocol.SetSpindleAsync(direction);

        stream.Received(1).WriteCommand(expected);
        protocol.Dispose();
    }

    [Fact]
    public async Task ToggleCoolant_SendsTheFloodByte()
    {
        var (protocol, stream) = Create();

        await protocol.ToggleCoolantAsync(CoolantKind.Flood);

        stream.Received(1).WriteByte(GrblConstants.CMD_OVERRIDE_COOLANT_FLOOD_TOGGLE);
        protocol.Dispose();
    }

    [Fact]
    public async Task ToggleCoolant_SendsTheMistByte()
    {
        var (protocol, stream) = Create();

        await protocol.ToggleCoolantAsync(CoolantKind.Mist);

        stream.Received(1).WriteByte(GrblConstants.CMD_OVERRIDE_COOLANT_MIST_TOGGLE);
        protocol.Dispose();
    }

    // ── Overrides: a dial states a difference, the protocol picks the steps ──

    [Fact]
    public async Task AFeedStepOfFiftyPercent_IsFiveCoarseStepsUp()
    {
        var (protocol, stream) = Create();

        await protocol.StepFeedOverrideAsync(50);

        stream.Received(5).WriteByte(GrblConstants.CMD_OVERRIDE_FEED_COARSE_PLUS);
        stream.DidNotReceive().WriteByte(GrblConstants.CMD_OVERRIDE_FEED_FINE_PLUS);
        protocol.Dispose();
    }

    [Fact]
    public async Task AFeedDifferenceThatIsNotATen_UsesTheFineStep()
    {
        var (protocol, stream) = Create();

        await protocol.StepFeedOverrideAsync(-5);

        stream.Received(5).WriteByte(GrblConstants.CMD_OVERRIDE_FEED_FINE_MINUS);
        stream.DidNotReceive().WriteByte(GrblConstants.CMD_OVERRIDE_FEED_COARSE_MINUS);
        protocol.Dispose();
    }

    [Fact]
    public async Task ADifferenceOfZero_SendsNothing()
    {
        var (protocol, stream) = Create();

        await protocol.StepFeedOverrideAsync(0);

        stream.DidNotReceive().WriteByte(Arg.Any<byte>());
        protocol.Dispose();
    }

    [Fact]
    public async Task ASpindleStepOfTwentyPercent_IsTwoCoarseStepsUp()
    {
        var (protocol, stream) = Create();

        await protocol.StepSpindleOverrideAsync(20);

        stream.Received(2).WriteByte(GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_PLUS);
        protocol.Dispose();
    }

    [Theory]
    [InlineData(25)]
    [InlineData(50)]
    [InlineData(100)]
    public async Task SetRapidOverride_MapsEachStopToItsByte(int percent)
    {
        var (protocol, stream) = Create();

        byte expected = percent switch
        {
            25 => GrblConstants.CMD_OVERRIDE_RAPID_LOW,
            50 => GrblConstants.CMD_OVERRIDE_RAPID_MEDIUM,
            _ => GrblConstants.CMD_OVERRIDE_RAPID_RESET,
        };

        await protocol.SetRapidOverrideAsync(percent);

        stream.Received(1).WriteByte(expected);
        protocol.Dispose();
    }

    // ── Tool table: the length the panel holds, written where a program's G43 finds it ──

    [Fact]
    public async Task SetToolLength_WritesTheToolTableEntry()
    {
        // 컨트롤러의 툴 테이블은 NVS에 남는다 — 앱이 측정한 길이를 컨트롤러에 남기는 유일한 경로다.
        var (protocol, stream) = Create();

        await protocol.SetToolLengthAsync(7, -12.5);

        stream.Received(1).WriteCommand("G10 L1 P7 Z-12.500");
        protocol.Dispose();
    }

    [Fact]
    public async Task SetToolLength_ForNoTool_WritesNothing()
    {
        var (protocol, stream) = Create();

        await protocol.SetToolLengthAsync(0, -12.5);

        stream.DidNotReceive().WriteCommand(Arg.Any<string>());
        protocol.Dispose();
    }

    [Fact]
    public async Task ApplyToolLength_NamesTheToolTheTableHolds()
    {
        var (protocol, stream) = Create();

        await protocol.ApplyToolLengthAsync(7);

        stream.Received(1).WriteCommand("G43 H7");
        protocol.Dispose();
    }

    [Fact]
    public async Task ApplyToolLength_ForNoTool_CancelsTheOffsetInForce()
    {
        // 공구 번호 0은 "적용된 오프셋을 취소하라"는 뜻이다 — 아무것도 보내지 않는 것과 다르다.
        var (protocol, stream) = Create();

        await protocol.ApplyToolLengthAsync(0);

        stream.Received(1).WriteCommand("G49");
        protocol.Dispose();
    }

    // ── Flow-control questions ──────────────────────────

    [Theory]
    [InlineData("ok", ResponseKind.Acknowledgement)]
    [InlineData("error:20", ResponseKind.Rejection)]
    [InlineData("ALARM:2", ResponseKind.Rejection)]
    [InlineData("[MSG:Probe connected]", ResponseKind.Other)]
    [InlineData("<Idle|MPos:0.000,0.000,0.000>", ResponseKind.Other)]
    public void ClassifyResponse_ReadsWhatTheLineMeans(string line, ResponseKind expected)
    {
        var (protocol, _) = Create();

        protocol.ClassifyResponse(line).Should().Be(expected);
        protocol.Dispose();
    }

    [Fact]
    public void ClassifySent_KnowsTheAppsOwnStatusPoll()
    {
        var (protocol, _) = Create();

        protocol.ClassifySent($"[RT:0x{GrblConstants.CMD_STATUS_REPORT_ALL:X2}]")
                .Should().Be(SentKind.StatusRequest);
        protocol.ClassifySent($"[RT:0x{GrblConstants.CMD_FEED_HOLD:X2}]")
                .Should().Be(SentKind.Other);
        protocol.Dispose();
    }

    [Fact]
    public void TryParseStatusLine_ReadsAReportAndRefusesAnythingElse()
    {
        var (protocol, _) = Create();

        protocol.TryParseStatusLine("<Idle|MPos:1.000,2.000,3.000>", out ControllerState state)
                .Should().BeTrue();
        state.State.Should().Be(ControllerStatus.Idle);
        state.MachinePosition.X.Should().Be(1d);

        protocol.TryParseStatusLine("ok", out _).Should().BeFalse();
        protocol.Dispose();
    }
}
