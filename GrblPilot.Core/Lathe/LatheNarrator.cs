/*
 * LatheNarrator.cs - part of ioSender Core library
 *
 * A step, a sequence and their settings said in the operator's own words.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Lathe;

/// <inheritdoc />
/// <remarks>
/// <para>
/// Sentences are built so that no Korean particle has to agree with a number: an axis list is appended
/// after a dash ("이동합니다 — X 20 · Z 5") rather than inside a phrase, and every size is written
/// through <see cref="N"/>. That is what keeps the text deterministic — a test can compare it, and the
/// same cut reads the same way wherever it is said.
/// </para>
/// <para>
/// The spindle direction is 정회전 (M3) and 역회전 (M4), the words the console's own spindle panel
/// uses. A thread is named the way it is bought: M16×1.5.
/// </para>
/// </remarks>
public sealed class LatheNarrator : ILatheNarrator
{
    /// <summary>Digits kept when a size is written out.</summary>
    private const string NumberFormat = "0.###";

    /// <summary>How many steps a one-line sequence summary spells out before counting the rest.</summary>
    private const int SummarySteps = 4;

    /// <inheritdoc />
    public string Step(LatheStep step, LatheParameters settings) => step.Type switch
    {
        LatheStepType.Rapid => Move("급속으로", step),
        LatheStepType.Feed => Move($"이송 {N(settings.FeedRate)} mm/min으로", step),
        LatheStepType.Facing => $"소재 끝을 {N(step.Depth)} mm 깎아 단면을 정리합니다.",
        LatheStepType.Turning => Turning(step),
        LatheStepType.Profiling =>
            $"단차를 냅니다 — {Ø(step.TargetDiameter)}까지, {N(step.Length)} mm 길이. 어깨는 그대로 남습니다.",
        LatheStepType.Grooving => Grooving(step),
        LatheStepType.Boring =>
            $"내경을 넓힙니다 — {Ø(step.StartDiameter)}에서 {Ø(step.TargetDiameter)}까지, 깊이 {N(step.Length)} mm.",
        LatheStepType.Threading =>
            $"나사를 냅니다 — {Thread(step.TargetDiameter, step.Pitch)}, 길이 {N(step.Length)} mm, " +
            $"{step.ThreadPasses}패스.",
        LatheStepType.SpindleOn => Spindle(step, settings),
        LatheStepType.SpindleOff => "스핀들을 정지합니다.",
        LatheStepType.ToolChange => $"{step.ToolNumber}번 공구로 바꿉니다.",
        LatheStepType.Dwell => $"{N(step.DwellSeconds)}초 멈춥니다.",
        _ => string.IsNullOrWhiteSpace(step.Text) ? "메모." : $"메모 — {step.Text}",
    };

    /// <inheritdoc />
    public string Summary(LatheStep step, LatheParameters settings) => step.Type switch
    {
        LatheStepType.Rapid => Axes("급속", step),
        LatheStepType.Feed => Axes("이송", step),
        LatheStepType.Facing => $"단면 {N(step.Depth)} mm",
        LatheStepType.Turning => step.StartDiameter.Equals(step.EndDiameter)
            ? $"외경 {Ø(step.EndDiameter)}, {N(step.Length)} mm"
            : $"외경 {Ø(step.StartDiameter)}→{Ø(step.EndDiameter)}, {N(step.Length)} mm",
        LatheStepType.Profiling => $"단차 {Ø(step.TargetDiameter)}, {N(step.Length)} mm",
        LatheStepType.Grooving => step.TargetDiameter > 0
            ? $"홈 {Ø(step.TargetDiameter)}, 폭 {N(step.GrooveWidth)} mm"
            : $"절단 {N(step.Length)} mm",
        LatheStepType.Boring => $"내경 {Ø(step.StartDiameter)}→{Ø(step.TargetDiameter)}, {N(step.Length)} mm",
        LatheStepType.Threading => $"나사 {Thread(step.TargetDiameter, step.Pitch)}, {N(step.Length)} mm",
        LatheStepType.SpindleOn => SpindleSpeed(step, settings) is double rpm
            ? $"스핀들 {N(rpm)} rpm {(step.Clockwise ? "정" : "역")}"
            : $"스핀들 {(step.Clockwise ? "정회전" : "역회전")}",
        LatheStepType.SpindleOff => "스핀들 정지",
        LatheStepType.ToolChange => $"공구 {step.ToolNumber}",
        LatheStepType.Dwell => $"대기 {N(step.DwellSeconds)}초",
        _ => "메모",
    };

    /// <inheritdoc />
    public string Sequence(LatheSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);

        if (sequence.IsEmpty)
            return "아직 단계가 없습니다.";

        string[] labels = sequence.Steps
            .Take(SummarySteps)
            .Select(step => Summary(step, sequence.Settings))
            .ToArray();

        string text = $"{sequence.Steps.Count}단계 — {string.Join(" → ", labels)}";

        return sequence.Steps.Count > SummarySteps
            ? $"{text} 외 {sequence.Steps.Count - SummarySteps}단계"
            : text;
    }

    /// <inheritdoc />
    public string Settings(LatheParameters settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var parts = new List<string>
        {
            $"소재 {Ø(settings.StockDiameter)}",
            $"이송 {N(settings.FeedRate)}",
            $"절입 {N(settings.StepDown)}",
        };

        if (settings.SpindleMode == SpindleSpeedMode.ConstantSurface)
        {
            parts.Add($"표면속도 {N(settings.SurfaceSpeed)} m/min");

            if (settings.MaxRpm > 0)
                parts.Add($"상한 {N(settings.MaxRpm)} rpm");
        }
        else if (settings.SpindleRpm > 0)
        {
            parts.Add($"스핀들 {N(settings.SpindleRpm)} rpm");
        }

        return string.Join(" · ", parts);
    }

    // ── Sentences ───────────────────────────────────────

    /// <summary>A move, said without a particle having to agree with a number.</summary>
    private static string Move(string how, LatheStep step)
    {
        string axes = Axes(string.Empty, step);
        return axes.Length == 0 ? $"{how} 제자리에 머뭅니다." : $"{how} 이동합니다 — {axes}.";
    }

    /// <summary>A move's target, or nothing when it names no axis.</summary>
    private static string Axes(string lead, LatheStep step)
    {
        var parts = new List<string>();

        if (step.X is double x)
            parts.Add($"X {N(x)}");

        if (step.Z is double z)
            parts.Add($"Z {N(z)}");

        string axes = string.Join(" · ", parts);
        return lead.Length == 0 || axes.Length == 0 ? axes : $"{lead} {axes}";
    }

    /// <summary>Turn the outside down — straight when both ends are the same size, a taper when not.</summary>
    private static string Turning(LatheStep step) =>
        step.StartDiameter.Equals(step.EndDiameter)
            ? $"외경을 {Ø(step.StartDiameter)}에서 {Ø(step.EndDiameter)}까지 {N(step.Length)} mm 깎습니다."
            : $"테이퍼를 냅니다 — {Ø(step.StartDiameter)}에서 {Ø(step.EndDiameter)}까지, " +
              $"{N(step.Length)} mm 길이.";

    /// <summary>A groove, or a parting cut when it goes to the centre.</summary>
    private static string Grooving(LatheStep step) =>
        step.TargetDiameter > 0
            ? $"홈을 파냅니다 — 길이 {N(step.Length)} mm 지점에 {Ø(step.TargetDiameter)}, " +
              $"폭 {N(step.GrooveWidth)} mm."
            : $"길이 {N(step.Length)} mm 지점에서 절단합니다.";

    /// <summary>Start the spindle at its own speed, or at the sequence's when it names none.</summary>
    private static string Spindle(LatheStep step, LatheParameters settings) =>
        SpindleSpeed(step, settings) is double rpm
            ? $"스핀들을 {N(rpm)} rpm {(step.Clockwise ? "정회전" : "역회전")}으로 돌립니다."
            : $"스핀들을 {(step.Clockwise ? "정회전" : "역회전")}으로 돌립니다.";

    /// <summary>The speed a spindle start uses: its own, or the sequence's, or none at all.</summary>
    private static double? SpindleSpeed(LatheStep step, LatheParameters settings)
    {
        if (step.SpindleRpm > 0)
            return step.SpindleRpm;

        return settings.SpindleRpm > 0 ? settings.SpindleRpm : null;
    }

    // ── Text helpers ────────────────────────────────────

    /// <summary>A number written invariantly.</summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);

    /// <summary>A diameter, as a turner writes it.</summary>
    private static string Ø(double diameter) => $"Ø{N(diameter)}";

    /// <summary>A thread, the way it is bought.</summary>
    private static string Thread(double diameter, double pitch) => $"M{N(diameter)}×{N(pitch)}";
}
