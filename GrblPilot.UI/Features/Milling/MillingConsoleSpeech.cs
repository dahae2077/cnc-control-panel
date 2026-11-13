/*
 * MillingConsoleSpeech.cs - part of ioSender UI library
 *
 * The console's Korean: every question it asks, every answer button, and the way out of a refusal.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The words the console says, in the order the conversation says them.
/// </summary>
/// <remarks>
/// <para>
/// The sentences live with the code rather than in a resource dictionary, as the milling narrator's and
/// the lathe console's do: they are the console's dialect — "여기를 X0 Y0로", "헛돌리기" — and a scenario
/// or a test reads exactly what the operator will read. The view's own labels (titles, help) stay in the
/// dictionaries; what is here is talk.
/// </para>
/// <para>
/// Numbers are written invariantly and never as "-0", so the same cut is said the same way on every
/// locale. A sentence that carries a value is a method rather than a format string, which keeps the
/// caller from passing the arguments in the wrong order.
/// </para>
/// </remarks>
internal static class MillingConsoleSpeech
{
    // ── ① Stock ─────────────────────────────────────────

    public const string StockQuestion = "소재가 얼마나 됩니까? 가로·세로·두께를 눌러 주세요.";
    public const string StockRecommended = "100 × 50 × 20 (추천)";
    public const string StockLast = "지난번과 같게";
    public const string StockCustom = "직접 넣기";
    public const string StockCustomHint = "가로·세로·두께를 숫자로 눌러 넣고 '확인'을 누르세요.";
    public const string NoLastStock = "지난번 소재가 없습니다. 가로·세로·두께를 직접 넣어 주세요.";
    public const string StockInvalid = "가로·세로·두께는 0보다 커야 합니다.";

    public static string StockReadBack(MillingStock stock) =>
        $"가로 {N(stock.Width)}, 세로 {N(stock.Height)}, 두께 {N(stock.Thickness)}mm. "
        + "소재 왼쪽 앞 모서리를 0으로 잡습니다.";

    // ── ② Tool ──────────────────────────────────────────

    public const string ToolQuestion = "어떤 날을 꽂았습니까? 날 지름을 눌러 주세요.";
    public const string Recommended = "(추천)";
    public const string ToolChangeQuestion = "공구를 바꿉니다. 바꾼 뒤 '바꿨습니다'를 누르세요.";
    public const string ToolChanged = "바꿨습니다";

    public static string ToolReadBack(MillingTool tool) =>
        $"{N(tool.Diameter)}mm {Kind(tool.Kind)}로 깎습니다. 날이 소재 위로 10mm 이상 나왔는지 눈으로 확인하세요.";

    public static string ToolName(MillingTool tool, bool recommended = false) =>
        $"{N(tool.Diameter)}mm {Kind(tool.Kind)}" + (recommended ? " " + Recommended : string.Empty);

    // ── ③ Origin ────────────────────────────────────────

    public const string OriginQuestion =
        "X0 Y0를 잡겠습니다. 공구를 소재 왼쪽 앞 모서리에 대고 '여기를 0으로'를 누르세요.";
    public const string OriginXy = "여기를 X0 Y0로";
    public const string OriginZ = "Z0 잡기";
    public const string OriginZQuestion = "공구를 소재 윗면에 대고 'Z0'를 누르세요.";
    public const string JogCoarse = "10mm씩 움직이기";
    public const string JogFine = "1mm씩 움직이기";

    /// <summary>The distance the jog keys will move by, said after the operator picks one.</summary>
    public static string JogStepSay(double step) => $"이제 {N(step)}mm씩 움직입니다.";
    public const string OriginXyNeeded = "X0 Y0를 먼저 잡으세요. '여기를 X0 Y0로'를 누르면 됩니다.";
    public const string OriginXyDone =
        "X0 Y0 잡았습니다. 이제 소재 윗면에 공구를 대고 'Z0'를 누르세요.";
    public const string OriginZDone = "Z0 잡았습니다. 확인으로 10mm 올렸다가 1mm 내려오겠습니다.";
    public const string OriginChecked =
        "원점을 잡았습니다. X0 Y0는 소재 왼쪽 앞 모서리, Z0는 윗면입니다. 무엇을 깎을까요?";
    public const string OriginCheckFailed =
        "Z0 확인 이동이 실패했습니다. Z0가 소재 윗면이 맞습니까? 기계 범위를 벗어나면 다시 잡아 주세요.";
    public const string JogNotHere = "지금은 원점을 잡을 때만 움직일 수 있습니다.";

    // ── ④ Shape ─────────────────────────────────────────

    public const string ShapeQuestion = "무엇을 깎을까요? 그림을 누르세요.";
    public const string Yes = "맞아요";
    public const string Edit = "고치기";
    public const string ShapeEdit = "다시 고르세요.";

    public static string ShapeReadBack(MillingOperation operation, MillingParameters parameters) =>
        operation switch
        {
            MillingOperation.Face or MillingOperation.RectangularPocket or MillingOperation.Contour =>
                $"{ShapeName(operation)}. 가로 {N(parameters.Width)}, 세로 {N(parameters.Height)} — 맞습니까?",
            MillingOperation.CircularPocket =>
                $"{ShapeName(operation)}. 지름 {N(parameters.Diameter)} — 맞습니까?",
            MillingOperation.Slot =>
                $"{ShapeName(operation)}. 길이 {N(parameters.SlotLength)} — 맞습니까?",
            _ => $"{ShapeName(operation)}. Ø{N(parameters.ToolDiameter)} 구멍 — 맞습니까?",
        };

    // ── ⑤ Depth and feeds ───────────────────────────────

    public const string MaterialQuestion = "재질이 무엇입니까?";
    public const string Apply = "이대로";
    public const string Slower = "더 천천히";
    public const string Custom = "직접 넣기";
    public const string CustomNumbers = "깊이와 이송을 숫자로 넣고 '이대로'를 누르세요.";
    public const string NoAdvice = "아직 추천값이 없습니다. 재질을 먼저 고르세요.";

    // ── ⑥ Air run ───────────────────────────────────────

    public const string AirRunStart = "헛돌리기 시작";
    public const string AirRunSkip = "건너뛰기";
    public const string AirRunParked = "헛돌리기를 시작합니다. 소재에는 닿지 않습니다.";
    public const string AirRunDone = "헛돌리기 끝. 소재에 닿지 않았습니다. 이제 깎아도 됩니다.";
    public const string AirRunSkipped = "헛돌리기를 건너뜁니다. 지난번과 같은 작업입니다.";
    public const string AirRunFailed = "헛돌리기가 끝까지 가지 못했습니다. 소재를 확인하고 다시 하세요.";

    public static string AirRunQuestion(double height) =>
        $"소재 위 {N(height)}mm에서 한 번 돌려 보겠습니다. 소재에는 닿지 않습니다.";

    public static string AirRunSkipQuestion(double height) =>
        $"지난번과 같습니다. 헛돌리기를 건너뛸까요? (소재 위 {N(height)}mm)";

    // ── ⑦ Cut ───────────────────────────────────────────

    public const string CutQuestion =
        "이제 깎습니다. 소재 고정·공구 조임·비상정지 위치를 확인하셨습니까?";
    public const string CutStart = "확인했습니다 — 시작";
    public const string Cancel = "취소";
    public const string SpindleOn = "켰습니다";
    public const string Cutting = "깎기 시작합니다.";
    public const string CutCancelled = "깎지 않았습니다. 준비되면 다시 시작하세요.";
    public const string CutDone = "끝났습니다. Z를 10mm 올리고 공구를 세워 두었습니다.";
    public const string CutFailed = "프로그램이 끝까지 가지 못했습니다. Z 위치와 소재를 확인하세요.";
    public const string Busy = "프로그램이 돌고 있습니다. 먼저 멈추세요.";
    public const string NoProgram = "프로그램을 만들 수 없습니다. 앞 단계의 숫자를 확인하세요.";
    public const string Pause = "일시정지";
    public const string Resume = "계속";
    public const string Stop = "정지";
    public const string Paused = "일시정지했습니다. '계속'을 누르면 이어서 갑니다.";
    public const string Resumed = "이어서 갑니다.";
    public const string Stopped = "멈췄습니다. 공구가 소재에 있는지 확인하세요.";
    public const string NotRunning = "지금은 돌고 있는 프로그램이 없습니다.";

    /// <summary>The cut's own progress: which level, where the tool is, and how much is left.</summary>
    public static string CutProgress(int pass, int passes, double z, int minutes) =>
        $"{pass}단계 / {passes}단계 · 지금 Z {N(z)} · 남은 {minutes}분";

    /// <summary>The air run's progress: counted in the program's own lines, above the stock.</summary>
    public static string AirRunProgress(int line, int lines) =>
        $"헛돌리기 {line}/{lines}";

    // ── ⑧ Finish ────────────────────────────────────────

    public const string FinishQuestion = "치수를 재 보세요. 다음은 무엇을 할까요?";
    public const string More = "이어서 깎기";
    public const string Again = "같은 작업 한 번 더";
    public const string Done = "끝내기";
    public const string DoneWord = "끝냈습니다";
    public const string MoreSay = "이어서 깎습니다. 원점은 그대로입니다. 무엇을 깎을까요?";
    public const string AgainSay = "같은 작업을 한 번 더 합니다. 원점은 그대로입니다.";

    public static string FinishSummary(MillingJob job, MillingOriginState origin) =>
        $"지금까지: {(string.Join(" → ", job.Operations.Select(o => ShapeName(o.Operation))) is { Length: > 0 } plan ? plan : "아직 없음")}. "
        + (origin.IsSet ? "원점은 그대로입니다." : "원점은 잡히지 않았습니다.");

    // ── Undo ────────────────────────────────────────────

    public const string NothingToUndo = "되돌릴 단계가 없습니다.";
    public const string UndoWhileRunning = "프로그램이 돌고 있습니다. 먼저 멈추세요.";

    public static string Undone(string step) => $"'{step}'로 돌아왔습니다.";
    public const string AirRunInvalidated = " 헛돌리기부터 다시 해야 합니다.";

    // ── Names ───────────────────────────────────────────

    /// <summary>The eight steps' names, in order, for the band.</summary>
    public static IReadOnlyList<string> Band { get; } =
        ["소재", "공구", "원점", "모양", "깊이·이송", "헛돌리기", "절삭", "마무리"];

    public static string StepName(MillingConsoleStep step) => Band[(int)step];

    public static string ShapeName(MillingOperation operation) => operation switch
    {
        MillingOperation.Face => "면 다듬기",
        MillingOperation.RectangularPocket => "네모 파기",
        MillingOperation.CircularPocket => "원 파기",
        MillingOperation.Slot => "홈",
        MillingOperation.Contour => "외곽 따내기",
        _ => "구멍",
    };

    public static string MaterialName(MillingMaterial material) => material switch
    {
        MillingMaterial.Aluminium => "알루미늄",
        MillingMaterial.Wood => "목재",
        MillingMaterial.Mdf => "MDF",
        MillingMaterial.Acrylic => "아크릴",
        _ => "황동",
    };

    private static string Kind(MillingToolKind kind) => kind switch
    {
        MillingToolKind.EndMill => "엔드밀",
        MillingToolKind.VBit => "V날",
        _ => "드릴",
    };

    /// <summary>A value as a sentence writes it: invariant, and never "-0".</summary>
    public static string N(double value) =>
        (value == 0 ? 0 : value).ToString("0.###", CultureInfo.InvariantCulture);
}
