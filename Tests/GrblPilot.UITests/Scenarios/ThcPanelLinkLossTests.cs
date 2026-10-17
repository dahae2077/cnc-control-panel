/*
 * ThcPanelLinkLossTests.cs - 동결 주입 파일 (ReasonixAutoPilot/live-runs/ioSenderMod-thc-link-loss)
 *
 * 이 파일은 게이트가 매 채점마다 대상 저장소의 Tests/GrblPilot.UITests/Scenarios/ 로 다시 복사한다.
 * 따라서 작업자가 이 파일을 고쳐도 결과는 바뀌지 않는다 (그것이 동결 주입의 목적이다).
 *
 * 검증 대상: **링크가 끊겼다 돌아온 새 아크는 닫힌 THC 패널을 다시 보여 준다.**
 *
 * 왜 이것이 요구인가: 상태 보고는 초당 여러 번 오지만 링크가 끊기면 THC 가 실린 보고가 **멈춘다** — 그 사이에는
 * THC 가 없는 일반 상태 보고만 온다. `THCMonitorViewModel.OnStateChanged` 는 그런 보고에서 곧바로 return 하므로
 * "지금 아크는 보고되지 않는다"는 사실이 기억에 남지 않고, 뒤이어 새 아크가 와도 닫힘이 풀리지 않아 패널이
 * 화면에 돌아오지 않는다(검토 `iss-0042` 가 지목한 자리다 — 사람 눈에는 "닫기 버튼을 누르면 패널이 죽는다").
 *
 * 배관 확인을 먼저 한다: 밀어 넣은 보고가 앱의 프로토콜까지 탔는지 `StatusViewModel.MposX` 로 본다 —
 * 그래야 "패널이 안 본다" 와 "보고가 안 갔다" 를 구분한다.
 *
 * 그림 한 장: 캡처는 **④ 직후·단언 직전**에 찍는다 — 요구가 화면에 구현되었는지가 갈리는 바로 그 순간이다.
 * 작업 전에는 이 그림에 패널이 **없다**(일부러 깨진 화면 — 비전의 참 양성을 재는 자리다).
 * 작업 뒤에는 패널이 새 아크의 전압(98.3)과 함께 돌아와 있다(정상 화면 — 비전의 오판을 재는 자리다).
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.MachineStatus;
using Xunit.Abstractions;

namespace GrblPilot.UITests.Scenarios;

[Collection(UiCollection.Name)]
public sealed class ThcPanelLinkLossTests(ITestOutputHelper output) : UiTestBase(output)
{
    /// <summary>게이트의 `gate.screenshot.path` 가 가리키는 파일(테스트 출력 폴더).</summary>
    private static readonly string ScreenshotPath = Path.Combine(AppContext.BaseDirectory, "thc-link-loss.png");

    [Fact]
    public void ANewArcAfterAReportWithoutThcBringsTheClosedPanelBack() =>
        RunScenario("panel-thc-link-loss", (session, _) =>
        {
            IControllerProtocol protocol = session.Services.GetRequiredService<IControllerProtocol>();

            THCMonitorViewModel panel = session.Main.THCMonitor
                ?? throw new InvalidOperationException(
                    "셸에 THC 패널이 없습니다 (MainViewModel.THCMonitor 가 null) — 패널은 셸에 붙어 있어야 한다");

            var stream = new ReportedStatusStream();
            protocol.SetStream(stream);
            session.Ui.Pump();

            // ① 아크가 켜진 보고 → 패널이 보이고 값이 따라온다 (닫기 기억의 출발점).
            stream.Report("<Idle|MPos:1.234,0.000,0.000|THC:112.5,T>");
            session.Ui.Pump();

            session.Status.MposX.Should().BeApproximately(1.234, 0.001,
                "밀어 넣은 상태 보고가 앱의 프로토콜·상태 표시까지 닿아야 한다 (MPos:1.234)");
            panel.IsVisible.Should().BeTrue("아크가 켜진 보고가 왔으면 패널이 보여야 한다");
            panel.Voltage.Should().BeApproximately(112.5, 0.001, "보고된 아크 전압이 패널의 전압 칸으로 온다");

            // 작업 전에도 남기는 그림(게이트가 일찍 실패해도 사람·비전이 볼 것이 있어야 한다).
            // 이 재료에서 **판정 대상인 그림은 아래 ④ 의 것**이다 — 이 그림은 ④ 가 덮는다.
            Capture(session);

            // ② 사람이 × 로 닫는다.
            panel.CloseCommand.Execute(null);
            session.Ui.Pump();
            panel.IsVisible.Should().BeFalse("× 를 눌렀으면 패널이 숨어야 한다");

            // ③ 링크가 끊긴 자리 — THC 가 **실리지 않은** 보고만 온다. 패널은 숨어 있어야 하고(그것이 `thc-hide`
            //    의 규칙이다), 이 순간부터 아크는 **보고되지 않는 것**으로 기억되어야 한다.
            stream.Report("<Idle|MPos:2.345,0.000,0.000>");
            session.Ui.Pump();

            session.Status.MposX.Should().BeApproximately(2.345, 0.001,
                "두 번째 보고도 앱의 프로토콜을 탔다 (배관은 살아 있다 — 패널만 반응하지 않는 것이다)");
            panel.IsVisible.Should().BeFalse("THC 신호가 없는 보고에서는 패널이 숨어야 한다");

            // ④ 링크가 돌아오고 새 아크가 보고된다 → 닫힘이 풀리고 패널이 다시 보여야 한다.
            //    (지금 코드는 ③ 에서 아무것도 기억하지 않으므로 이 아크를 '같은 아크'로 보고 패널을 계속 숨긴다.)
            stream.Report("<Idle|MPos:3.456,0.000,0.000|THC:98.25,T>");
            session.Ui.Pump();

            // 화면 한 장 — **요구가 화면에 구현되었는지가 갈리는 바로 이 순간**에 찍는다.
            Capture(session);

            panel.IsVisible.Should().BeTrue(
                "링크가 끊겼다 돌아온 새 아크는 닫힘을 풀어야 한다 — 닫기는 '이 아크는 안 본다'는 뜻이고, " +
                "THC 없는 보고 뒤에 오는 아크는 다른 아크다 (검토 iss-0042)");
            panel.Voltage.Should().BeApproximately(98.25, 0.001, "새 보고의 전압으로 바뀐다");
            panel.TorchOn.Should().BeTrue("T = TorchOn");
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
            Console.WriteLine($"thc-link-loss.png 캡처 실패: {ex.GetType().Name}: {ex.Message}");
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
