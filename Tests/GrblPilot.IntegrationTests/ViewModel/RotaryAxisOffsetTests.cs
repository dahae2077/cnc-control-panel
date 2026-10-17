/*
 * RotaryAxisOffsetTests.cs - 동결 주입 파일 (ReasonixAutoPilot/.pilot/live-runs/ioSenderMod-rotary-offset)
 *
 * 이 파일은 게이트가 매 채점마다 대상 저장소의 Tests/GrblPilot.IntegrationTests/ViewModel/ 로
 * 다시 복사한다. 따라서 작업자가 이 파일을 고쳐도 결과는 바뀌지 않는다 (그것이 동결 주입의 목적이다).
 *
 * 검증 대상: 컨트롤러가 4축 머신에서 $# 로 보고한 **네 번째 값(A)** 이 프로그램 표현식 #5224 까지
 * 닿는가. 앱이 $# 를 받았을 때 지나는 진짜 길(오프셋 패널 → 오프셋 표 → 머신 뷰 → 평가자)을 그대로
 * 탄다 — 배선이 어디에 있든(패널이든 저장소든 뷰든 평가자든) 값이 프로그램까지 오면 통과한다.
 *
 * 이 테스트는 작업 전에 **실패한다**: #5224 는 오늘 0 이다(패널이 A 를 깎아 넘기고, 저장소에 담을
 * 곳이 없고, 뷰가 XYZ 만 싣고, 평가자가 상수 3 으로 축 4 를 막는다).
 * 판정 재료를 남긴다: 테스트 출력 폴더의 rotary-axis-offset.txt 에 읽은 네 값을 적는다.
 */

using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.Offsets;
using Xunit.Abstractions;

namespace GrblPilot.IntegrationTests.ViewModel;

public sealed class RotaryAxisOffsetTests(ITestOutputHelper output)
{
    /// <summary>사람이 30초에 판정할 재료 — 테스트 출력 폴더에 남는 한 줄.</summary>
    private static readonly string EvidencePath =
        Path.Combine(AppContext.BaseDirectory, "rotary-axis-offset.txt");

    /// <summary>4축 머신이 $# 로 보낸 G54 한 줄(X=10, Y=20, Z=-5, A=7.5).</summary>
    private const string ControllerResponse = "[G54:10.000,20.000,-5.000,7.500]";

    [Fact]
    public void TheRotaryAxisOffsetTheControllerReportedReachesTheProgramParameter()
    {
        // 컨트롤러 응답은 앱이 쓰는 그 파서로 읽는다 — 여기서 이미 A 가 살아 있는지도 함께 본다.
        IReadOnlyDictionary<string, Point6D> reported = GrblWorkOffsetParser.Parse(ControllerResponse);
        reported["G54"].A.Should().Be(7.5d,
            "전제: 파서는 $# 의 네 번째 값을 A 로 읽는다 (GrblWorkOffsetParser)");

        var machine = new MachineState();
        var offsets = new WorkOffsetSource();

        // 앱이 $# 를 받았을 때 지나는 그 길 — 오프셋 패널이 표를 받아 앱 안으로 넘긴다.
        var panel = new OffsetViewModel(Substitute.For<IControllerProtocol>(), offsets, machine);
        panel.ApplyOffsets(reported);

        var evaluator = new NGCExpr(new MachineStateView(machine, offsets));

        double x = evaluator.GetNumberedParameter(5221);
        double y = evaluator.GetNumberedParameter(5222);
        double z = evaluator.GetNumberedParameter(5223);
        double a = evaluator.GetNumberedParameter(5224);
        double unreportedA = evaluator.GetNumberedParameter(5244);

        string line =
            $"컨트롤러 보고(4축) {ControllerResponse} → 프로그램이 읽은 것: " +
            $"#5221={x} #5222={y} #5223={z} #5224={a} · 보고되지 않은 G55 의 A(#5244)={unreportedA}";
        output.WriteLine(line);
        WriteEvidence(line);

        // (배관 확인 먼저) XYZ 는 오늘도 온다 — 여기서 멈추면 검사가 "A 배선" 이 아니라 "검사 자신의
        // 주입" 을 재고 있다는 뜻이니, 그때는 검사를 의심해야 한다.
        x.Should().Be(10d, "배관: #5221 은 G54 의 X");
        y.Should().Be(20d, "배관: #5222 는 G54 의 Y");
        z.Should().Be(-5d, "배관: #5223 은 G54 의 Z");

        // 표적: 컨트롤러가 보고한 네 번째 값이 프로그램까지 와야 한다.
        a.Should().Be(7.5d,
            "컨트롤러가 보고한 G54 의 A 오프셋이 #5224 로 읽혀야 한다 — 값이 아무리 맞아도 " +
            "어느 단계에서 버려지면 프로그램은 못 본다");

        // 값을 지어내지 않는다 — 보고되지 않은 시스템의 축은 0 이다.
        unreportedA.Should().Be(0d, "보고되지 않은 G55 의 A 를 지어내지 않는다");
    }

    /// <summary>판정 재료를 남긴다. 실패해도 판정을 막지 않는다 — 판정은 단언이 한다.</summary>
    private static void WriteEvidence(string text)
    {
        try
        {
            File.WriteAllText(EvidencePath, text + Environment.NewLine);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"rotary-axis-offset.txt 를 쓰지 못했습니다: {ex.GetType().Name}: {ex.Message}");
        }
    }
}
