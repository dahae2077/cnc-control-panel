/*
 * ThcPanelSignalTests.cs - 동결 주입 파일 (ReasonixAutoPilot/live-runs/ioSenderMod-thc-panel)
 *
 * 이 파일은 게이트가 매 채점마다 대상 저장소의 Tests/GrblPilot.UITests/Scenarios/ 로 다시 복사한다.
 * 따라서 작업자가 이 파일을 고쳐도 결과는 바뀌지 않는다 (그것이 동결 주입의 목적이다).
 *
 * 검증 대상: 컨트롤러가 보낸 상태 보고가 **화면의 THC 패널**까지 실제로 닿는가.
 * 앱의 진짜 조립(AddGrblPilotApp)에서 프로토콜을 꺼내 쓰고, 셸이 들고 있는 패널(MainViewModel.THCMonitor)을
 * 단언한다 — 배선이 어디에 있든(뷰모델이든 서비스든) 앱이 실제로 반영하면 통과한다.
 *
 * 이 시나리오는 게이트의 수용 명령이기도 하고, `gate.screenshot` 의 캡처 명령이기도 하다:
 * 판정이 끝나면 패널(보이지 않으면 창 전체)을 `thc-panel.png` 로 남겨 작업자에게 이미지로 보여준다.
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.MachineStatus;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

[Collection(UiCollection.Name)]
public sealed class ThcPanelSignalTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>
    /// 게이트의 `gate.screenshot.path` 가 가리키는 파일(테스트 출력 폴더) — 작업자가 화면을 눈으로 본다.
    /// </summary>
    private static readonly string ScreenshotPath = Path.Combine(AppContext.BaseDirectory, "thc-panel.png");

    /// <summary>
    /// 컨트롤러가 THC 신호를 보고하면 패널이 그 값을 따라가야 한다.
    /// </summary>
    /// <remarks>
    /// 신호 글자 표는 <c>GrblConstants.THCSIGNALS = "AERTOVHDUBF"</c> 이고 비트는 <c>THCSignals</c> 열거형이다:
    /// A=ArcOk(1) E=THCEnabled(2) R=THCActive(4) T=TorchOn(8) O=OhmicProbe(16) V=VelocityLock(32)
    /// H=VoidLock(64) D=Down(128) U=Up(256) B=Breakaway(512) F=FloatSwitch(1024).
    /// </remarks>
    [Fact]
    public void ThePanelFollowsTheThcSignalsTheControllerReports() =>
        RunScenario("panel-thc-signals", (session, _) =>
        {
            IControllerProtocol protocol = session.Services.GetRequiredService<IControllerProtocol>();

            THCMonitorViewModel panel = session.Main.THCMonitor
                ?? throw new InvalidOperationException(
                    "셸에 THC 패널이 없습니다 (MainViewModel.THCMonitor 가 null) — 패널은 셸에 붙어 있어야 한다");

            var stream = new ReportedStatusStream();
            protocol.SetStream(stream);
            session.Ui.Pump();

            // 아직 컨트롤러가 아무 신호도 보고하지 않았다 — 패널은 숨어 있어야 한다.
            // (늘 켜 두는 것은 "화면에 1이 뜬다" 는 계약을 가짜로 만드는 것이다.)
            panel.IsVisible.Should().BeFalse(
                "THC 신호를 받기 전에는 패널이 숨어 있어야 한다 (뷰가 Visibility 를 IsVisible 에 묶고 있다)");

            // 첫 보고: 아크 전압 112.5V, 신호 A·E·R·T (ArcOk · THCEnabled · THCActive · TorchOn).
            stream.Report("<Idle|MPos:1.234,0.000,0.000|THC:112.5,AERT>");
            session.Ui.Pump();

            // (배관 확인 먼저) 밀어 넣은 보고가 앱의 프로토콜을 실제로 탔는가 — 상태 표시(StatusViewModel)가
            // 같은 이벤트를 구독하므로 위치가 움직여 있으면 배관은 살아 있다. 여기서 멈추면 검사가
            // "THC 배선" 이 아니라 "검사 자신의 주입" 을 재고 있다는 뜻이니, 그때는 검사를 의심해야 한다.
            session.Status.MposX.Should().BeApproximately(1.234, 0.001,
                "밀어 넣은 상태 보고가 앱의 프로토콜·상태 표시까지 닿아야 한다 (MPos:1.234)");

            // (화면 남기기) 판정 전에 찍는다 — 지금 화면이 어떤지가 다음 차례의 재료다.
            CaptureScreen(session, panel);

            panel.IsVisible.Should().BeTrue(
                "컨트롤러가 THC 신호를 보고했으면 패널이 보여야 한다 — 값이 아무리 맞아도 숨어 있으면 사람은 못 본다");
            panel.Voltage.Should().BeApproximately(112.5, 0.001,
                "보고된 아크 전압이 패널의 전압 칸(Voltage)으로 온다");
            panel.ArcOk.Should().BeTrue("A = ArcOk");
            panel.ThcEnabled.Should().BeTrue("E = THCEnabled");
            panel.ThcActive.Should().BeTrue("R = THCActive");
            panel.TorchOn.Should().BeTrue("T = TorchOn");

            // 보고에 없던 글자는 꺼져 있어야 한다 — 켜진 채로 두면 패널이 거짓말을 한다.
            panel.OhmicProbe.Should().BeFalse("O 를 보고하지 않았다");
            panel.VelocityLock.Should().BeFalse("V 를 보고하지 않았다");
            panel.VoidLock.Should().BeFalse("H 를 보고하지 않았다");
            panel.Down.Should().BeFalse("D 를 보고하지 않았다");
            panel.Up.Should().BeFalse("U 를 보고하지 않았다");
            panel.Breakaway.Should().BeFalse("B 를 보고하지 않았다");
            panel.FloatSwitch.Should().BeFalse("F 를 보고하지 않았다");

            // 두 번째 보고: 전압 98.25V, 신호 T·D·B — 한 번 켜지고 마는 스위치가 아님을 본다.
            stream.Report("<Idle|MPos:2.345,0.000,0.000|THC:98.25,TDB>");
            session.Ui.Pump();

            panel.Voltage.Should().BeApproximately(98.25, 0.001, "다음 보고가 오면 전압도 따라 바뀐다");
            panel.TorchOn.Should().BeTrue("T = TorchOn (계속 켜져 있다)");
            panel.Down.Should().BeTrue("D = Down");
            panel.Breakaway.Should().BeTrue("B = Breakaway");
            panel.ArcOk.Should().BeFalse("이번 보고에 A 가 없다 — 꺼져야 한다");
            panel.ThcEnabled.Should().BeFalse("이번 보고에 E 가 없다 — 꺼져야 한다");
            panel.ThcActive.Should().BeFalse("이번 보고에 R 가 없다 — 꺼져야 한다");
            panel.Up.Should().BeFalse("이번 보고에 U 가 없다 — 꺼져야 한다");
            panel.IsVisible.Should().BeTrue("신호가 계속 오는 동안 패널은 보인 채여야 한다");

            // 마지막 화면을 한 장 더 — 값이 든 패널이 남는다.
            CaptureScreen(session, panel);
        });

    /// <summary>
    /// 화면을 남긴다 — 패널이 보이면 그 패널을, 숨어 있으면 창 전체를(왜 안 보이는지 사람이 본다).
    /// 캡처 실패가 판정을 막지 않는다: 판정은 단언이 한다.
    /// </summary>
    private static void CaptureScreen(UiSession session, THCMonitorViewModel panel)
    {
        try
        {
            if (panel.IsVisible)
                session.Ui.CaptureElement("thc.view", ScreenshotPath);
            else
                session.Ui.Capture(ScreenshotPath);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"thc-panel.png 캡처 실패: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>
    /// 소켓 없이 상태 보고를 밀어 넣는 스트림 — 앱이 실제로 쓰는 그 자리에 꽂힌다
    /// (<c>IControllerProtocol.SetStream</c>).
    /// </summary>
    private sealed class ReportedStatusStream : ICommunicationStream
    {
        public event EventHandler<string> DataReceived = delegate { };

        public bool IsOpen => true;

        public int OutCount => 0;

        public StreamType Type => StreamType.Tcp;

        public CommandState State { get; set; }

        /// <summary>컨트롤러가 한 줄을 보낸 것처럼 만든다 (프로토콜의 수신 경로 그대로 탄다).</summary>
        public void Report(string line) => DataReceived(this, line);

        public int ReadByte() => -1;

        public void WriteByte(byte data)
        {
        }

        public void WriteBytes(byte[] bytes, int length)
        {
        }

        public void WriteCommand(string command)
        {
        }

        public void PurgeQueue()
        {
        }

        public void Dispose()
        {
        }
    }
}
