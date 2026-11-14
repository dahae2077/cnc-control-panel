/*
 * MillingSpeech.cs - part of ioSender UI library
 *
 * What the milling screen says while a program is in flight: the air run, the hold, and the way out.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The sentences a run earns, in Korean, with the numbers in them.
/// </summary>
/// <remarks>
/// <para>
/// The sentences live with the code rather than in a resource dictionary, as the narrator's do: they are
/// the machine-side talk — 공중 주행, 일시정지 — and a scenario or a test reads exactly what the operator
/// will read. The screen's own labels (titles, fields) stay in the dictionaries.
/// </para>
/// <para>
/// Numbers are written invariantly and never as "-0", so the same run is said the same way on every
/// locale.
/// </para>
/// </remarks>
internal static class MillingSpeech
{
    /// <summary>What is said as the lifted program starts.</summary>
    public const string AirRunParked = "공중 주행을 시작합니다. 소재에는 닿지 않습니다.";

    /// <summary>What is said when the lifted program finished its last line.</summary>
    public const string AirRunDone = "공중 주행 끝. 소재에 닿지 않았습니다. 이제 작업에 올릴 수 있습니다.";

    /// <summary>What is said when the lifted program did not finish.</summary>
    public const string AirRunFailed = "공중 주행이 끝까지 가지 못했습니다. 소재를 확인하고 다시 하세요.";

    /// <summary>What is said when the job could not be turned into a program at all.</summary>
    public const string NoProgram = "프로그램을 만들 수 없습니다. 작업과 숫자를 확인하세요.";

    /// <summary>What is said while the feed is held.</summary>
    public const string Paused = "일시정지했습니다. '계속'을 누르면 이어서 갑니다.";

    /// <summary>What is said when the run carries on.</summary>
    public const string Resumed = "이어서 갑니다.";

    /// <summary>What is said when the operator stops the run.</summary>
    public const string Stopped = "멈췄습니다. 공구가 소재에 있는지 확인하세요.";

    /// <summary>What the stop button says when nothing is running.</summary>
    public const string NotRunning = "지금은 돌고 있는 프로그램이 없습니다.";

    /// <summary>The air run's progress: counted in the program's own lines, above the stock.</summary>
    /// <param name="line">How many lines the sender has finished.</param>
    /// <param name="lines">How many lines the lifted program has.</param>
    public static string AirRunProgress(int line, int lines) => $"공중 주행 {N(line)}/{N(lines)}";

    /// <summary>A value as a sentence writes it: invariant, and never "-0".</summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString("0.###", CultureInfo.InvariantCulture);
}
