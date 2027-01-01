/*
 * GrblProtocolTests.cs - part of ioSender Core test library
 *
 * v0.02 / 2026-10-09
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Grbl;

public class GrblProtocolTests
{
    private static ICommunicationStream CreateMockStream()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);
        return stream;
    }

    [Fact]
    public async Task SendRealTimeCommand_SendsByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.SendRealTimeCommandAsync(GrblConstants.CMD_RESET);

        stream.Received(1).WriteByte(GrblConstants.CMD_RESET);
        protocol.Dispose();
    }

    [Fact]
    public async Task SendLineAsync_AppendsNewline()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.SendLineAsync("G0 X10");

        stream.Received(1).WriteCommand("G0 X10");
        protocol.Dispose();
    }

    [Fact]
    public async Task SoftResetAsync_SendsResetByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.SoftResetAsync();

        stream.Received(1).WriteByte(GrblConstants.CMD_RESET);
        protocol.Dispose();
    }

    [Fact]
    public async Task FeedHoldAsync_SendsFeedHoldByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.FeedHoldAsync();

        stream.Received(1).WriteByte(GrblConstants.CMD_FEED_HOLD);
        protocol.Dispose();
    }

    [Fact]
    public async Task CycleStartAsync_SendsCycleStartByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.CycleStartAsync();

        stream.Received(1).WriteByte(GrblConstants.CMD_CYCLE_START);
        protocol.Dispose();
    }

    [Fact]
    public async Task JogCancelAsync_SendsJogCancelByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.JogCancelAsync();

        stream.Received(1).WriteByte(GrblConstants.CMD_JOG_CANCEL);
        protocol.Dispose();
    }

    // Grbl has no "set this override to N%" frame: a target is walked in 10% coarse steps and then
    // 1% fine steps. Getting that split wrong leaves the dial and the controller disagreeing.
    [Fact]
    public async Task StepFeedOverrideAsync_WalksCoarseThenFineSteps()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.StepFeedOverrideAsync(12);

        Received.InOrder(() =>
        {
            stream.WriteByte(GrblConstants.CMD_OVERRIDE_FEED_COARSE_PLUS);
            stream.WriteByte(GrblConstants.CMD_OVERRIDE_FEED_FINE_PLUS);
            stream.WriteByte(GrblConstants.CMD_OVERRIDE_FEED_FINE_PLUS);
        });
        stream.DidNotReceive().WriteByte(GrblConstants.CMD_OVERRIDE_FEED_COARSE_MINUS);
        protocol.Dispose();
    }

    [Fact]
    public async Task StepSpindleOverrideAsync_NegativeDeltaUsesMinusSteps()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.StepSpindleOverrideAsync(-21);

        Received.InOrder(() =>
        {
            stream.WriteByte(GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_MINUS);
            stream.WriteByte(GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_MINUS);
            stream.WriteByte(GrblConstants.CMD_OVERRIDE_SPINDLE_FINE_MINUS);
        });
        stream.DidNotReceive().WriteByte(GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_PLUS);
        protocol.Dispose();
    }

    // The 100% reset is its own frame (0x90 / 0x99), not a run of -10% steps: the dial can be
    // walked back with a single byte instead of up to ten.
    [Fact]
    public async Task ResetFeedOverrideAsync_SendsTheFeedResetByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.ResetFeedOverrideAsync();

        stream.Received(1).WriteByte(GrblConstants.CMD_OVERRIDE_FEED_RESET);
        stream.DidNotReceive().WriteByte(GrblConstants.CMD_OVERRIDE_FEED_COARSE_MINUS);
        stream.DidNotReceive().WriteByte(GrblConstants.CMD_OVERRIDE_FEED_FINE_MINUS);
        protocol.Dispose();
    }

    [Fact]
    public async Task ResetSpindleOverrideAsync_SendsTheSpindleResetByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.ResetSpindleOverrideAsync();

        stream.Received(1).WriteByte(GrblConstants.CMD_OVERRIDE_SPINDLE_RESET);
        stream.DidNotReceive().WriteByte(GrblConstants.CMD_OVERRIDE_SPINDLE_COARSE_MINUS);
        stream.DidNotReceive().WriteByte(GrblConstants.CMD_OVERRIDE_SPINDLE_FINE_MINUS);
        protocol.Dispose();
    }

    [Theory]
    [InlineData(25, GrblConstants.CMD_OVERRIDE_RAPID_LOW)]
    [InlineData(50, GrblConstants.CMD_OVERRIDE_RAPID_MEDIUM)]
    [InlineData(100, GrblConstants.CMD_OVERRIDE_RAPID_RESET)]
    [InlineData(37, GrblConstants.CMD_OVERRIDE_RAPID_RESET)]
    public async Task SetRapidOverrideAsync_MapsTheControllersThreeStops(int percent, byte expected)
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.SetRapidOverrideAsync(percent);

        stream.Received(1).WriteByte(expected);
        protocol.Dispose();
    }

    [Fact]
    public async Task GetIdentityAsync_SendsDollarI()
    {
        var stream = CreateMockStream();
        // When WriteCommand is called, raise DataReceived to complete the awaiting TCS
        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(callInfo =>
              {
                  stream.DataReceived += Raise.Event<EventHandler<string>>(
                      stream, "[VER:1.3b.20201109:someid]");
              });

        var protocol = new GrblProtocol(stream);

        var result = await protocol.GetIdentityAsync();

        stream.Received(1).WriteCommand(GrblConstants.CMD_GETINFO_EXTENDED);
        result.Should().NotBeNull();
        protocol.Dispose();
    }

    [Fact]
    public async Task LoadSettingsAsync_ParsesResponse()
    {
        var stream = CreateMockStream();
        var esResponse = "0|0|Step pulse|us|5|###0.000|3|100\n1|0|Step idle|ms|5|###0|0|255\n";
        var dollarDollarResponse = "$0=10.000\n$1=255\n";
        var egResponse = "0|Motor control\nok\n";

        int callCount = 0;
        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(callInfo =>
              {
                  string cmd = callInfo.Arg<string>();
                  string response = callCount switch
                  {
                      0 => esResponse,           // $ES
                      1 => dollarDollarResponse, // $$
                      2 => egResponse,           // $EG
                      _ => string.Empty
                  };
                  callCount++;

                  // Fire DataReceived per line (like real stream does)
                  foreach (var line in response.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                  {
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, line);
                  }
              });

        var protocol = new GrblProtocol(stream);

        var settings = await protocol.LoadSettingsAsync();

        stream.Received().WriteCommand(GrblConstants.CMD_GETSETTINGSDETAILS);
        stream.Received().WriteCommand(GrblConstants.CMD_GETSETTINGS);
        stream.Received().WriteCommand(GrblConstants.CMD_GETSETTINGSGROUPS);
        settings.Should().HaveCount(2);
        settings[0].Id.Should().Be(0);
        settings[0].Name.Should().Be("Step pulse");
        settings[0].Value.Should().Be("10.000");
        settings[0].GroupName.Should().Be("Motor control");
        settings[1].Id.Should().Be(1);
        settings[1].Name.Should().Be("Step idle");
        settings[1].Value.Should().Be("255");
        protocol.Dispose();
    }

    /// <summary>
    /// 설정 덤프는 `$id=value` 줄로 답한다. 그 사이에 `[…]` 가 보이면 그건 다른 쪽(상태 푸시)이 보낸
    /// 것이므로 설정으로 읽으면 목록이 오염된다 — 설정 수집은 브래킷 줄을 버린다.
    /// </summary>
    [Fact]
    public async Task LoadSettingsAsync_IgnoresABracketedPushBetweenAnswerLines()
    {
        var stream = CreateMockStream();
        var esResponse = "0|0|Step pulse|us|5|###0.000|3|100\n1|0|Step idle|ms|5|###0|0|255\n";
        var dollarDollarResponse = "$0=10.000\n$1=255\n";
        var egResponse = "0|Motor control\nok\n";

        int callCount = 0;
        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(callInfo =>
              {
                  string response = callCount switch
                  {
                      0 => esResponse,
                      1 => dollarDollarResponse,
                      2 => egResponse,
                      _ => string.Empty
                  };
                  callCount++;

                  foreach (var line in response.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, line);

                  // A push arriving mid-dump: it answers nothing, it is not a line of this answer.
                  stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[MSG:Probe connected]");
              });

        var protocol = new GrblProtocol(stream);

        var settings = await protocol.LoadSettingsAsync();

        settings.Should().HaveCount(2, "a bracketed line is somebody else's push, not a setting");
        settings[0].Value.Should().Be("10.000");
        settings[1].Value.Should().Be("255");
        protocol.Dispose();
    }

    /// <summary>
    /// `includeBracketed` 는 그 줄을 답으로 볼지 정한다: 설정 덤프는 `$id=value` 로 답하므로 브래킷
    /// 줄은 남의 푸시이고(`false`), `$I+` 핸드셰이크는 브래킷 줄로만 답한다(`true`).
    /// </summary>
    [Fact]
    public async Task SendAndCollectAsync_KeepsBracketedLinesOnlyWhenAskedFor()
    {
        var stream = CreateMockStream();

        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(callInfo =>
              {
                  stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[VER:1.1f.20230401:grblHAL]");
                  stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[OPT:VL,IR]");
                  stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "ok");
              });

        var protocol = new GrblProtocol(stream);

        IReadOnlyList<string> withoutBracketed = await protocol.SendAndCollectAsync("$ES", includeBracketed: false);
        withoutBracketed.Should().BeEmpty("브래킷 줄은 이 명령의 답이 아니다");

        IReadOnlyList<string> withBracketed = await protocol.SendAndCollectAsync("$I+", includeBracketed: true);
        withBracketed.Should().HaveCount(2, "핸드셰이크는 브래킷 줄로 답한다");
        withBracketed[0].Should().Contain("VER:");

        protocol.Dispose();
    }

    [Fact]
    public async Task SendAndCollectAsync_IncludeBracketed_CapturesDiagAndWizDiagLines()
    {
        var stream = CreateMockStream();

        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(callInfo =>
              {
                  string cmd = callInfo.Arg<string>();
                  if (cmd == "$DIAG")
                  {
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[DIAG:VER=1|UP=100|BOOT=1|RST=POR|IWDG=0|FAULT=0|PREV_UP=0]");
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[WIZDIAG:STATE=IDLE|LAST=OK]");
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[WIZDIAG2:STEPS=0]");
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "ok");
                  }
                  else if (cmd == "$DIAG=BIN")
                  {
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[DIAGBIN:BEGIN len=4]");
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "AQIDBA==");
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[DIAGBIN:END]");
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "ok");
                  }
              });

        var protocol = new GrblProtocol(stream);

        IReadOnlyList<string> diagLines = await protocol.SendAndCollectAsync("$DIAG", includeBracketed: true);
        diagLines.Should().Equal(
            "[DIAG:VER=1|UP=100|BOOT=1|RST=POR|IWDG=0|FAULT=0|PREV_UP=0]",
            "[WIZDIAG:STATE=IDLE|LAST=OK]",
            "[WIZDIAG2:STEPS=0]");

        IReadOnlyList<string> binLines = await protocol.SendAndCollectAsync("$DIAG=BIN", includeBracketed: true);
        binLines.Should().Equal(
            "[DIAGBIN:BEGIN len=4]",
            "AQIDBA==",
            "[DIAGBIN:END]");

        protocol.Dispose();
    }

    [Fact]
    public async Task ACommandThatWasAbandoned_DoesNotSwallowTheNextAnswer()
    {
        // A command whose wait times out stays in the pending queue unless it is taken out: the next
        // line the controller sent went to that dead waiter, and the command actually waiting for it
        // timed out in turn. One lost answer poisoned every exchange after it.
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        // Nothing answers this one, and the caller gives up quickly.
        using (var abandoned = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
        {
            string timedOut = await protocol.SendAndWaitAsync(GrblConstants.CMD_GETINFO, abandoned.Token);

            timedOut.Should().BeEmpty("the command was never answered");
        }

        // The next command is answered normally.
        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(_ => stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "ok"));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        string answer = await protocol.SendAndWaitAsync(GrblConstants.CMD_GETSETTINGS, cts.Token);

        answer.Should().Be("ok", "the abandoned waiter must not eat this answer");

        protocol.Dispose();
    }

    [Fact]
    public async Task SendAndWaitAsync_IgnoresAdvisoryBracketLines_AndReturnsErrorResponse()
    {
        var stream = CreateMockStream();
        int step = 0;

        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(_ =>
              {
                  if (step++ == 0)
                  {
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[MSG:Check syntax]");
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "[GC:G0 G54]");
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "error:2");
                  }
                  else
                  {
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "ok");
                  }
              });

        var protocol = new GrblProtocol(stream);
        string? observedMsg = null;
        int observedError = -1;
        protocol.MessageReceived += (_, m) => observedMsg = m;
        protocol.ErrorReceived += (_, code) => observedError = code;

        string first = await protocol.SendAndWaitAsync("G0 X10+10");
        string second = await protocol.SendAndWaitAsync("G0 X0");

        first.Should().Be("error:2", "[MSG:...] / [GC:...] must not terminate SendAndWaitAsync early");
        second.Should().Be("ok", "the exchange after an error must remain in sync");
        observedMsg.Should().Be("[MSG:Check syntax]");
        observedError.Should().Be(2);

        protocol.Dispose();
    }

    // ── Settings are asked for once per link ─────────────────────────────────────
    //
    // 두 소비자가 같은 목록을 필요로 한다: 설정 패널(`SettingsViewModel`, 연결 시 로드)과 머신 모델
    // (`MachineModelUpdater`, 이동 한계 $130-$132). 각자 묻으면 연결할 때마다 $ES/$$/$EG 가 두 번
    // 나가고(관측: 연결 직후 시퀀스가 그대로 두 번) 약 190줄을 두 번 받는다. 답은 연결마다 같으므로
    // 프로토콜이 한 번만 묻고 나눠 준다.

    [Fact]
    public async Task LoadSettingsAsync_AsksTheControllerOncePerLink()
    {
        var stream = CreateMockStream();
        AnswerSettings(stream);
        var protocol = new GrblProtocol(stream);

        var first = await protocol.LoadSettingsAsync();
        var second = await protocol.LoadSettingsAsync();

        stream.Received(1).WriteCommand(GrblConstants.CMD_GETSETTINGSDETAILS);
        stream.Received(1).WriteCommand(GrblConstants.CMD_GETSETTINGS);
        stream.Received(1).WriteCommand(GrblConstants.CMD_GETSETTINGSGROUPS);
        second.Should().BeSameAs(first, "두 번째 소비자는 같은 목록을 받는다");
        protocol.Dispose();
    }

    [Fact]
    public async Task LoadSettingsAsync_OverlappingCallers_ShareOneExchange()
    {
        var stream = CreateMockStream();
        AnswerSettings(stream);
        var protocol = new GrblProtocol(stream);

        // 연결 직후처럼 두 소비자가 겹쳐서 묻는다 (하나는 기다리지 않고 시작한다).
        Task<IReadOnlyList<ControllerSetting>> settings = protocol.LoadSettingsAsync();
        Task<IReadOnlyList<ControllerSetting>> travel = protocol.LoadSettingsAsync();

        await Task.WhenAll(settings, travel);

        stream.Received(1).WriteCommand(GrblConstants.CMD_GETSETTINGS);
        protocol.Dispose();
    }

    [Fact]
    public async Task LoadSettingsAsync_AfterANewLink_AsksAgain()
    {
        var first = CreateMockStream();
        AnswerSettings(first);
        var protocol = new GrblProtocol(first);
        await protocol.LoadSettingsAsync();

        // 새 연결 = 새 컨트롤러. 이전 연결의 답을 그대로 쓰면 안 된다.
        var second = CreateMockStream();
        AnswerSettings(second);
        protocol.SetStream(second);

        await protocol.LoadSettingsAsync();

        second.Received(1).WriteCommand(GrblConstants.CMD_GETSETTINGSDETAILS);
        second.Received(1).WriteCommand(GrblConstants.CMD_GETSETTINGS);
        second.Received(1).WriteCommand(GrblConstants.CMD_GETSETTINGSGROUPS);
        protocol.Dispose();
    }

    [Fact]
    public async Task SavingASetting_DropsTheSharedSettings()
    {
        var stream = CreateMockStream();
        AnswerSettings(stream);
        var protocol = new GrblProtocol(stream);
        await protocol.LoadSettingsAsync();

        await protocol.SaveSettingAsync(0, 10.0);
        await protocol.LoadSettingsAsync();

        // 저장하면 값이 바뀌었다 — 다음 읽기는 컨트롤러에 다시 물어야 한다.
        stream.Received(2).WriteCommand(GrblConstants.CMD_GETSETTINGS);
        protocol.Dispose();
    }

    /// <summary>Fake controller: $ES/$$/$EG 는 목록을, 그 밖의 명령은 ok 를 답한다.</summary>
    private static void AnswerSettings(ICommunicationStream stream) =>
        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(callInfo =>
              {
                  string response = callInfo.Arg<string>() switch
                  {
                      GrblConstants.CMD_GETSETTINGSDETAILS => "0|0|Step pulse|us|5|###0.000|3|100\n",
                      GrblConstants.CMD_GETSETTINGS => "$0=10.000\n",
                      GrblConstants.CMD_GETSETTINGSGROUPS => "0|Motor control\nok\n",
                      _ => "ok\n"
                  };

                  foreach (string line in response.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, line);
              });
}
