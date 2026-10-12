/*
 * ThcPanelHideTests.cs - 동결 주입 파일 (ReasonixAutoPilot/live-runs/ioSenderMod-thc-hide)
 *
 * 이 파일은 게이트가 매 채점마다 대상 저장소의 Tests/GrblPilot.UITests/Scenarios/ 로 다시 복사한다.
 * 따라서 작업자가 이 파일을 고쳐도 결과는 바뀌지 않는다 (그것이 동결 주입의 목적이다).
 *
 * 검증 대상: THC 패널의 **보임/숨김 정책** — 컨트롤러가 THC 신호를 보고하면 보이고, THC 신호가 **없는**
 * 보고가 오면 다시 숨는다. 한 번 켜지면 계속 켜져 있는 스위치가 아니다(보고가 끊긴 채 값만 남아 있으면
 * 패널이 거짓말을 한다 — 마지막 신호를 지금 신호처럼 보여 준다).
 *
 * 배관 확인을 먼저 한다: 밀어 넣은 보고가 앱의 프로토콜까지 탔는지 `StatusViewModel.MposX` 로 본다 —
 * 그래야 "패널이 안 본다" 와 "보고가 안 갔다" 를 구분한다.
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.MachineStatus;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

[Collection(UiCollection.Name)]
public sealed class ThcPanelHideTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>게이트의 `gate.screenshot.path` 가 가리키는 파일(테스트 출력 폴더).</summary>
    private static readonly string ScreenshotPath = Path.Combine(AppContext.BaseDirectory, "thc-hide.png");

    [Fact]
    public void ThePanelHidesAgainWhenTheReportHasNoThcSignals() =>
        RunScenario("panel-thc-hide", (session, _) =>
        {
            IControllerProtocol protocol = session.Services.GetRequiredService<IControllerProtocol>();

            THCMonitorViewModel panel = session.Main.THCMonitor
                ?? throw new InvalidOperationException(
                    "셸에 THC 패널이 없습니다 (MainViewModel.THCMonitor 가 null) — 패널은 셸에 붙어 있어야 한다");

            var stream = new ReportedStatusStream();
            protocol.SetStream(stream);
            session.Ui.Pump();

            // 아직 컨트롤러가 아무 신호도 보고하지 않았다 — 패널은 숨어 있어야 한다.
            panel.IsVisible.Should().BeFalse("THC 신호를 받기 전에는 패널이 숨어 있어야 한다");

            // ① THC 신호가 담긴 보고 → 패널이 보이고 값이 따라온다.
            stream.Report("<Idle|MPos:1.234,0.000,0.000|THC:112.5,AERT>");
            session.Ui.Pump();

            session.Status.MposX.Should().BeApproximately(1.234, 0.001,
                "밀어 넣은 상태 보고가 앱의 프로토콜·상태 표시까지 닿아야 한다 (MPos:1.234)");
            panel.IsVisible.Should().BeTrue("컨트롤러가 THC 신호를 보고했으면 패널이 보여야 한다");
            panel.Voltage.Should().BeApproximately(112.5, 0.001, "보고된 아크 전압이 패널의 전압 칸으로 온다");
            panel.TorchOn.Should().BeTrue("T = TorchOn");

            Capture(session);

            // ② THC 신호가 **없는** 보고 → 패널이 다시 숨는다(이것이 이 작업의 핵심이다).
            stream.Report("<Idle|MPos:2.345,0.000,0.000>");
            session.Ui.Pump();

            session.Status.MposX.Should().BeApproximately(2.345, 0.001,
                "두 번째 보고도 앱의 프로토콜을 탔다 (배관은 살아 있다 — 패널만 반응하지 않는 것이다)");
            panel.IsVisible.Should().BeFalse(
                "THC 신호가 없는 보고가 왔으면 패널이 다시 숨어야 한다 — 보고가 끊긴 채 마지막 값을 보여 주면 " +
                "사람은 그것을 지금 신호로 읽는다");

            // ③ 다시 THC 신호가 오면 또 보인다 — 숨김은 '영구히 꺼짐'이 아니라 '지금 보고에 따른 상태'다.
            stream.Report("<Idle|MPos:3.456,0.000,0.000|THC:98.25,TDB>");
            session.Ui.Pump();

            panel.IsVisible.Should().BeTrue("다시 THC 신호가 오면 패널이 또 보여야 한다");
            panel.Voltage.Should().BeApproximately(98.25, 0.001, "새 보고의 전압으로 바뀐다");
            panel.TorchOn.Should().BeTrue("T = TorchOn");
            panel.ArcOk.Should().BeFalse("이번 보고에 A 가 없다 — 꺼져야 한다");

            Capture(session);
        });

    /// <summary>화면 한 장 — 창 전체를 찍는다(요소 캡처는 부모 오프셋 함정이 있어 이 작업의 판정과 무관하다).</summary>
    private static void Capture(UiSession session)
    {
        try
        {
            session.Ui.Capture(ScreenshotPath);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"thc-hide.png 캡처 실패: {ex.GetType().Name}: {ex.Message}");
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
