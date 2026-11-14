/*
 * MillingNarrator.cs - part of ioSender Core library
 *
 * The console's Korean: the read-back, the job in one line, and the sentence for every refusal.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Milling;

/// <inheritdoc />
/// <remarks>
/// <para>
/// The sentences are written for a hand at the machine, not for a programmer: no G-code words, no axis
/// offsets, no controller state names. Numbers are written invariantly so the same cut reads the same way
/// on every locale, and a diameter is always prefixed with Ø.
/// </para>
/// <para>
/// A manual spindle is said out loud ("손으로 켜세요") because the program will not start it. When the
/// job's spindle is program-controlled the same sentence drops the note — the operator hears exactly what
/// the program is going to do.
/// </para>
/// </remarks>
public sealed class MillingNarrator : IMillingNarrator
{
    /// <summary>Digits kept when a size is written out.</summary>
    private const string NumberFormat = "0.###";

    /// <inheritdoc />
    public string ReadBack(MillingOperationSpec operation, MillingMaterial material, MillingAdvice advice,
                           MillingProgram program, MillingSpindleControl spindle = MillingSpindleControl.Manual)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(advice);
        ArgumentNullException.ThrowIfNull(program);

        string spindleText = spindle == MillingSpindleControl.Program
            ? $"회전 {Rpm(advice.SpindleRpm)}"
            : $"회전 {Rpm(advice.SpindleRpm)} (손으로 켜세요)";

        string passes = advice.Passes > 0
            ? $"한 번에 {N(advice.StepDown)}mm씩 {advice.Passes}번"
            : "깊이 없음";

        return $"{Tool(advice.Tool)}, {Material(material)}, 깊이 {N(operation.Parameters.Depth)}mm — "
             + $"{passes}, 이송 {N(advice.FeedRate)}, {spindleText}. "
             + $"약 {Minutes(program)}분입니다.";
    }

    /// <inheritdoc />
    public string Plan(MillingJob job)
    {
        ArgumentNullException.ThrowIfNull(job);

        if (job.Operations.Count == 0)
            return "아직 작업이 없습니다.";

        string stock = $"소재 {N(job.Stock.Width)}×{N(job.Stock.Height)}×{N(job.Stock.Thickness)}mm";
        string operations = string.Join(" → ", job.Operations.Select(operation => Name(operation.Operation)));
        string spindle = job.SpindleControl == MillingSpindleControl.Manual
            ? " · 스핀들은 손으로 켭니다"
            : string.Empty;

        return $"{stock}, {job.Operations.Count}개 작업 — {operations}{spindle}.";
    }

    /// <inheritdoc />
    public string Summary(MillingProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);

        if (!program.IsValid)
            return "아직 프로그램이 없습니다.";

        string tools = program.ToolChanges > 0 ? $", 공구 {program.ToolChanges + 1}번" : string.Empty;

        return $"{program.Operations}개 작업 · {program.Passes}단계{tools} · 약 {Minutes(program)}분";
    }

    /// <inheritdoc />
    public string Explain(MillingSafetyIssue issue)
    {
        ArgumentNullException.ThrowIfNull(issue);

        return issue.Gate switch
        {
            MillingSafetyGate.Origin =>
                $"{WithAxis("원점이 아직 없습니다", issue.Axis)} 메인 화면의 '0으로'로 원점을 잡으세요.",

            MillingSafetyGate.Envelope => Envelope(issue),

            MillingSafetyGate.ToolHeight =>
                $"공구가 소재보다 {N(issue.AmountMm)}mm 아래에 있습니다. Z를 올린 뒤 시작하세요.",

            MillingSafetyGate.ZeroPlausible =>
                $"{issue.Axis}0가 기계 범위를 {N(issue.AmountMm)}mm 벗어납니다. 원점을 다시 잡아 주세요.",

            MillingSafetyGate.AirRun =>
                "이 작업은 아직 공중 주행하지 않았습니다. 공중 주행을 먼저 하세요.",

            MillingSafetyGate.Spindle => issue.Remedy == MillingSafetyRemedy.TurnOffSpindle
                ? "공중 주행 전에 스핀들을 끄세요."
                : "스핀들을 켜고 '스핀들을 켜고 확인했습니다'에 표시하세요.",

            MillingSafetyGate.ToolChange =>
                "지금 꽂힌 공구가 작업의 공구와 다릅니다. 공구를 맞추거나 화면의 지름을 고치세요.",

            _ => Job(issue),
        };
    }

    // ── Sentences ───────────────────────────────────────

    /// <summary>A box that runs past the machine: X/Y move the stock, Z changes the depth.</summary>
    private static string Envelope(MillingSafetyIssue issue) => issue.Axis == "Z"
        ? $"Z가 기계 행정을 {N(issue.AmountMm)}mm 넘습니다. 깊이를 줄이거나 Z0를 다시 잡으세요."
        : $"{issue.Axis}가 기계 행정을 {N(issue.AmountMm)}mm 넘습니다. 소재를 옮기거나 크기를 줄이세요.";

    /// <summary>A job that is not internally consistent: the fix is whichever value the finding names.</summary>
    private static string Job(MillingSafetyIssue issue) => issue.Remedy switch
    {
        MillingSafetyRemedy.ReduceDepth => $"깊이가 {N(issue.AmountMm)}mm 더 깊습니다. 깊이를 줄이세요.",
        MillingSafetyRemedy.ChangeTool => "이 공구로는 파낼 수 없습니다. 더 작은 공구로 바꾸세요.",
        _ => "작업 설정을 확인해 주세요.",
    };

    /// <summary>A sentence with the axes that need attention appended, if any.</summary>
    private static string WithAxis(string text, string axis) =>
        string.IsNullOrWhiteSpace(axis) ? text + "." : $"{text} — {axis}.";

    /// <summary>The program's time in whole minutes, never less than one.</summary>
    private static int Minutes(MillingProgram program) =>
        Math.Max(1, (int)Math.Ceiling(program.EstimatedTime.TotalMinutes));

    // ── Names ───────────────────────────────────────────

    private static string Tool(MillingTool tool) => $"{N(tool.Diameter)}mm {Kind(tool.Kind)}";

    private static string Kind(MillingToolKind kind) => kind switch
    {
        MillingToolKind.EndMill => "엔드밀",
        MillingToolKind.VBit => "V날",
        _ => "드릴",
    };

    private static string Material(MillingMaterial material) => material switch
    {
        MillingMaterial.Aluminium => "알루미늄",
        MillingMaterial.Wood => "목재",
        MillingMaterial.Mdf => "MDF",
        MillingMaterial.Acrylic => "아크릴",
        _ => "황동",
    };

    private static string Name(MillingOperation operation) => operation switch
    {
        MillingOperation.Face => "면 다듬기",
        MillingOperation.RectangularPocket => "네모 파기",
        MillingOperation.CircularPocket => "원 파기",
        MillingOperation.Slot => "홈",
        MillingOperation.Contour => "외곽 따내기",
        _ => "구멍",
    };

    /// <summary>A value as it is written into a sentence: invariant, and never "-0".</summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);

    /// <summary>A spindle speed as it is said: grouped by thousands.</summary>
    private static string Rpm(double value) =>
        value.ToString("#,0", CultureInfo.InvariantCulture);
}
