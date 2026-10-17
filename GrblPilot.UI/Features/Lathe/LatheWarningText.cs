/*
 * LatheWarningText.cs - part of ioSender UI library
 *
 * What the console says about a sequence before it runs: the warnings, in one line.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// Puts a sequence's warnings into the one line the console shows under its talk.
/// </summary>
/// <remarks>
/// <para>
/// Core reports <see cref="LatheWarning"/> as a kind and two numbers; the sentence is the console's
/// (and is localised here), the same rule <see cref="LatheError"/> follows. Only the first few are
/// spelled out — the rest are counted, because a line that scrolls sideways is a line nobody reads.
/// </para>
/// <para>
/// Nothing is refused: a warning names the step, the axis and how far out it is, and the operator
/// decides. That is why a warning is not an error and this class only ever writes a sentence.
/// </para>
/// </remarks>
public sealed class LatheWarningText
{
    /// <summary>How many warnings the line spells out before it starts counting.</summary>
    private const int Shown = 3;

    private readonly ILocalizationService? _localization;

    /// <summary>Builds the writer on the console's own language.</summary>
    public LatheWarningText(ILocalizationService? localization = null) => _localization = localization;

    /// <summary>The warnings as one line, or empty when there are none.</summary>
    /// <param name="warnings">What the sequence raised, in step order.</param>
    public string Compose(IReadOnlyList<LatheWarning> warnings)
    {
        ArgumentNullException.ThrowIfNull(warnings);

        if (warnings.Count == 0)
            return string.Empty;

        string text = string.Join(" · ", warnings.Take(Shown).Select(Describe));

        return warnings.Count > Shown
            ? text + " " + string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_MoreWarningsFormat", "외 {0}건"), warnings.Count - Shown)
            : text;
    }

    /// <summary>One warning as a sentence: which step, which axis, by how much.</summary>
    private string Describe(LatheWarning warning) => warning.Kind switch
    {
        LatheWarningKind.NoStock =>
            Text("Lathe_WarnNoStock", "소재가 없습니다 — 소재를 먼저 걸어 주세요."),

        LatheWarningKind.ChuckCollision => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_WarnChuckFormat", "{0}단계가 바 뒤로 들어갑니다 — Z {1}, 바는 {2}까지."),
            warning.StepIndex + 1, Number(warning.Value), Number(warning.Limit)),

        LatheWarningKind.StrokeExceeded => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_WarnStrokeFormat", "{0}단계가 {1} 스트로크를 넘습니다 — {2}, 한계 {3}."),
            warning.StepIndex + 1, warning.Axis, Number(warning.Value), Number(warning.Limit)),

        _ => Text("Lathe_WarnSpindle", "표면속도에 상한이 없습니다 — 상한 회전수를 정하세요."),
    };

    /// <summary>A size as the console writes it.</summary>
    private static string Number(double value) =>
        (value == 0 ? 0 : value).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A UI string in the operator's language.</summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
