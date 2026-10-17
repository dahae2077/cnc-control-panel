/*
 * LatheScript.cs - part of ioSender Core library
 *
 * The console's own file format: a lathe sequence as Korean text a person reads and edits.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Lathe;

/// <summary>
/// Reads and writes the console's Korean script — one line per step, in words a turner uses.
/// </summary>
/// <remarks>
/// <para>
/// The shape is deliberately plain, so the file can be opened in a text editor and fixed by hand:
/// </para>
/// <code>
/// [설정]
/// 소재 = 40
/// 절삭이송 = 200
///
/// [단계]
/// 단면 깊이 = 1
/// 외경 시작 = 20 끝 = 16 길이 = 30
/// 나사 지름 = 16 피치 = 1.5 길이 = 15 패스 = 4
/// </code>
/// <para>
/// A line is a <b>step</b> when it opens with a step word (<c>단면</c>, <c>외경</c>, <c>이송</c>, …) and
/// a <b>setting</b> otherwise (<c>이름 = 값</c>). <c>[설정]</c> and <c>[단계]</c> are read but only
/// there to help a person: a step word is what makes a line a step, wherever it stands. Everything
/// after <c>#</c> is a comment, and blank lines are ignored.
/// </para>
/// <para>
/// Only the fields a step's own kind reads are written and read, so the file says what each line
/// does and nothing else. Writing then reading returns the same sequence.
/// </para>
/// <para>
/// The spindle is <b>스핀들</b> — <c>스핀들</c>, <c>스핀들정지</c>, <c>스핀들모드</c>,
/// <c>스핀들회전</c> — the same word the screens use. It was <c>주축</c> until 2026-10-07, and those
/// words are still <b>read</b> (see <see cref="LegacyStepWords"/>): a script the operator saved
/// keeps working, and saving it again is what moves it to the current spelling.
/// </para>
/// </remarks>
public sealed class LatheScript : ILatheScript
{
    /// <summary>Digits kept when a value is written out.</summary>
    private const string NumberFormat = "0.###";

    /// <summary>Every step word, in the order they are listed to an operator.</summary>
    private static readonly (LatheStepType Type, string Word)[] StepWords =
    [
        (LatheStepType.Rapid, "급속"),
        (LatheStepType.Feed, "이송"),
        (LatheStepType.Facing, "단면"),
        (LatheStepType.Turning, "외경"),
        (LatheStepType.Profiling, "단차"),
        (LatheStepType.Grooving, "홈"),
        (LatheStepType.Boring, "내경"),
        (LatheStepType.Threading, "나사"),
        (LatheStepType.ToolChange, "공구"),
        (LatheStepType.SpindleOn, "스핀들"),
        (LatheStepType.SpindleOff, "스핀들정지"),
        (LatheStepType.Dwell, "대기"),
        (LatheStepType.Comment, "메모"),
    ];

    private static readonly Dictionary<string, LatheStepType> ByWord =
        StepWords.ToDictionary(pair => pair.Word, pair => pair.Type);

    /// <summary>
    /// Step words a script written earlier may carry, and what they mean now. They are read, never
    /// written: the spindle was 주축 before 2026-10-07, and a file saved then must keep loading.
    /// </summary>
    private static readonly Dictionary<string, LatheStepType> LegacyStepWords =
        new(StringComparer.Ordinal)
        {
            ["주축"] = LatheStepType.SpindleOn,
            ["주축정지"] = LatheStepType.SpindleOff,
        };

    // ── Writing ─────────────────────────────────────────

    /// <inheritdoc />
    public string Write(LatheSequence sequence) => Outline(sequence).Text;

    /// <inheritdoc />
    public LatheScriptOutline Outline(LatheSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);

        LatheParameters s = sequence.Settings;
        var lines = new List<string>();

        // The preface is written line for line with the program's own (LathePreface), so the script and
        // the GCode start on the same line — that is what a view lines the two up from.
        lines.AddRange(LathePreface.Script(sequence.Steps.Count));
        lines.Add(string.Empty);
        lines.Add("[설정]");
        lines.Add($"소재 = {N(s.StockDiameter)}");
        lines.Add($"소재길이 = {N(s.StockLength)}");
        lines.Add($"절삭이송 = {N(s.FeedRate)}");
        lines.Add($"플런지이송 = {N(s.PlungeFeedRate)}");
        lines.Add($"절입 = {N(s.StepDown)}");
        lines.Add($"안전거리 = {N(s.Clearance)}");
        lines.Add($"공구폭 = {N(s.ToolWidth)}");
        lines.Add($"스핀들모드 = {ModeWord(s.SpindleMode)}");
        lines.Add($"스핀들회전 = {N(s.SpindleRpm)}");
        lines.Add($"표면속도 = {N(s.SurfaceSpeed)}");
        lines.Add($"상한회전 = {N(s.MaxRpm)}");
        lines.Add($"나사방식 = {ThreadWord(s.ThreadMethod)}");
        lines.Add(string.Empty);
        lines.Add("[단계]");

        var stepLines = new List<int>(sequence.Steps.Count);

        foreach (LatheStep step in sequence.Steps)
        {
            stepLines.Add(lines.Count);
            lines.Add(StepLine(step));
        }

        return new LatheScriptOutline { Lines = lines, StepLines = stepLines };
    }

    /// <summary>One step, in the words its own kind reads.</summary>
    private static string StepLine(LatheStep step) => step.Type switch
    {
        LatheStepType.Comment => $"메모 {step.Text}",
        LatheStepType.SpindleOff => "스핀들정지",
        LatheStepType.SpindleOn => SpindleLine(step),
        LatheStepType.Dwell => $"대기 초 = {N(step.DwellSeconds)}",
        LatheStepType.Rapid => MoveLine("급속", step),
        LatheStepType.Feed => MoveLine("이송", step),
        LatheStepType.Facing => $"단면 깊이 = {N(step.Depth)}",
        LatheStepType.Turning =>
            $"외경 시작 = {N(step.StartDiameter)} 끝 = {N(step.EndDiameter)} 길이 = {N(step.Length)}",
        LatheStepType.Profiling => $"단차 지름 = {N(step.TargetDiameter)} 길이 = {N(step.Length)}",
        LatheStepType.Grooving =>
            $"홈 지름 = {N(step.TargetDiameter)} 길이 = {N(step.Length)} 폭 = {N(step.GrooveWidth)}",
        LatheStepType.Boring =>
            $"내경 시작 = {N(step.StartDiameter)} 지름 = {N(step.TargetDiameter)} 길이 = {N(step.Length)}",
        LatheStepType.ToolChange => $"공구 번호 = {step.ToolNumber}",
        _ => $"나사 지름 = {N(step.TargetDiameter)} 피치 = {N(step.Pitch)} " +
             $"길이 = {N(step.Length)} 패스 = {step.ThreadPasses}",
    };

    /// <summary>A move line — only the axes it actually sets.</summary>
    private static string MoveLine(string word, LatheStep step)
    {
        var parts = new List<string> { word };

        if (step.X is double x)
            parts.Add($"X = {N(x)}");

        if (step.Z is double z)
            parts.Add($"Z = {N(z)}");

        return string.Join(' ', parts);
    }

    /// <summary>A spindle line — its own speed when it has one, and the direction.</summary>
    private static string SpindleLine(LatheStep step)
    {
        var parts = new List<string> { "스핀들" };

        if (step.SpindleRpm > 0)
            parts.Add($"회전수 = {N(step.SpindleRpm)}");

        parts.Add($"방향 = {(step.Clockwise ? "정" : "역")}");
        return string.Join(' ', parts);
    }

    // ── Reading ─────────────────────────────────────────

    /// <summary>
    /// What a line's first word means: a step word, or one a script written earlier used. The older
    /// words are read and never written, so a file that names the spindle the old way still loads and
    /// comes back in the current spelling.
    /// </summary>
    private static LatheStepType? StepType(string word)
    {
        if (ByWord.TryGetValue(word, out LatheStepType type))
            return type;

        return LegacyStepWords.TryGetValue(word, out type) ? type : null;
    }

    /// <inheritdoc />
    public LatheScriptResult Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        LatheParameters settings = new();
        var steps = new List<LatheStep>();
        string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        for (int index = 0; index < lines.Length; index++)
        {
            int number = index + 1;
            string line = Uncomment(lines[index]);

            if (line.Length == 0 || line.StartsWith('['))
                continue;

            string head = FirstToken(line);

            if (StepType(head) is LatheStepType type)
            {
                (LatheStep? step, LatheScriptError error) = ParseStep(type, line, settings);

                if (error != LatheScriptError.None)
                    return LatheScriptResult.Invalid(new LatheScriptIssue(number, error));

                steps.Add(step!);
            }
            else
            {
                (LatheParameters next, LatheScriptError error) = ApplySetting(settings, line);

                if (error != LatheScriptError.None)
                    return LatheScriptResult.Invalid(new LatheScriptIssue(number, error));

                settings = next;
            }
        }

        return LatheScriptResult.Valid(new LatheSequence { Settings = settings, Steps = steps });
    }

    /// <summary>Reads one step of the given kind, or reports what it was missing.</summary>
    private static (LatheStep? Step, LatheScriptError Error) ParseStep(LatheStepType type, string line,
                                                                      LatheParameters settings)
    {
        if (type == LatheStepType.Comment)
            return (LatheStep.Comment(line[FirstToken(line).Length..].Trim()), LatheScriptError.None);

        var values = new StepReader(Values(line[FirstToken(line).Length..]));

        switch (type)
        {
            case LatheStepType.Rapid:
            case LatheStepType.Feed:
            {
                double? x = values.Has("X") ? values.Number("X") : null;
                double? z = values.Has("Z") ? values.Number("Z") : null;

                if (values.Error != LatheScriptError.None)
                    return (null, values.Error);
                if (x is null && z is null)
                    return (null, LatheScriptError.MissingValue);

                return (type == LatheStepType.Rapid ? LatheStep.Rapid(x, z) : LatheStep.Feed(x, z),
                        LatheScriptError.None);
            }

            case LatheStepType.Facing:
            {
                double depth = values.Number("깊이");
                return values.Error == LatheScriptError.None
                    ? (LatheStep.Facing(depth), LatheScriptError.None)
                    : (null, values.Error);
            }

            case LatheStepType.Turning:
            {
                double length = values.Number("길이");
                double start = values.Has("시작") ? values.Number("시작") : double.NaN;
                double end = values.Has("끝") ? values.Number("끝") : double.NaN;

                if (values.Error != LatheScriptError.None)
                    return (null, values.Error);

                // One end given means a straight cut: both sizes are the one that was written.
                if (double.IsNaN(start) && double.IsNaN(end))
                    return (null, LatheScriptError.MissingValue);

                if (double.IsNaN(start))
                    start = end;
                if (double.IsNaN(end))
                    end = start;

                return (LatheStep.Turning(start, end, length), LatheScriptError.None);
            }

            case LatheStepType.Profiling:
            {
                double diameter = values.Number("지름");
                double length = values.Number("길이");
                return values.Error == LatheScriptError.None
                    ? (LatheStep.Profiling(diameter, length), LatheScriptError.None)
                    : (null, values.Error);
            }

            case LatheStepType.Grooving:
            {
                double diameter = values.Number("지름");
                double length = values.Number("길이");
                double width = values.Number("폭", settings.ToolWidth);
                return values.Error == LatheScriptError.None
                    ? (LatheStep.Grooving(diameter, length, width), LatheScriptError.None)
                    : (null, values.Error);
            }

            case LatheStepType.Boring:
            {
                double start = values.Number("시작");
                double diameter = values.Number("지름");
                double length = values.Number("길이");
                return values.Error == LatheScriptError.None
                    ? (LatheStep.Boring(start, diameter, length), LatheScriptError.None)
                    : (null, values.Error);
            }

            case LatheStepType.Threading:
            {
                double diameter = values.Number("지름");
                double pitch = values.Number("피치", settings.Pitch);
                double length = values.Number("길이");
                int passes = values.Int("패스", 4);
                return values.Error == LatheScriptError.None
                    ? (LatheStep.Threading(diameter, pitch, length, passes), LatheScriptError.None)
                    : (null, values.Error);
            }

            case LatheStepType.SpindleOn:
            {
                double rpm = values.Number("회전수", 0);
                bool clockwise = values.Text("방향") != "역";
                return values.Error == LatheScriptError.None
                    ? (LatheStep.SpindleOn(rpm, clockwise), LatheScriptError.None)
                    : (null, values.Error);
            }

            case LatheStepType.Dwell:
            {
                double seconds = values.Number("초");
                return values.Error == LatheScriptError.None
                    ? (LatheStep.Dwell(seconds), LatheScriptError.None)
                    : (null, values.Error);
            }

            case LatheStepType.ToolChange:
            {
                int tool = values.Int("번호", 0);

                if (values.Error != LatheScriptError.None)
                    return (null, values.Error);

                return tool > 0
                    ? (LatheStep.ToolChange(tool), LatheScriptError.None)
                    : (null, LatheScriptError.MissingValue);
            }

            default:
                return (LatheStep.SpindleOff(), LatheScriptError.None);
        }
    }

    /// <summary>Applies one <c>이름 = 값</c> line to the settings every step shares.</summary>
    private static (LatheParameters Settings, LatheScriptError Error) ApplySetting(LatheParameters s,
                                                                                   string line)
    {
        int split = line.IndexOf('=');

        if (split < 0)
            return (s, LatheScriptError.UnknownSetting);

        string key = line[..split].Trim();
        string value = line[(split + 1)..].Trim();

        // The two settings that are words rather than numbers are read as words. Each has a second
        // spelling: what a script written before 2026-10-07 says for the same setting.
        switch (key)
        {
            case "스핀들모드":
            case "주축모드":
                return (s with
                {
                    SpindleMode = value == "표면"
                        ? SpindleSpeedMode.ConstantSurface
                        : SpindleSpeedMode.FixedSpeed,
                }, LatheScriptError.None);

            case "나사방식":
                return (s with
                {
                    ThreadMethod = value == "반복"
                        ? ThreadMethod.RepeatedPasses
                        : ThreadMethod.CannedCycle,
                }, LatheScriptError.None);
        }

        // The rest name a number, so a value that is not one is a typo the operator wants to hear about.
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            return (s, LatheScriptError.BadNumber);

        return key switch
        {
            "소재" => (s with { StockDiameter = number }, LatheScriptError.None),
            "소재길이" => (s with { StockLength = number }, LatheScriptError.None),
            "절삭이송" => (s with { FeedRate = number }, LatheScriptError.None),
            "플런지이송" => (s with { PlungeFeedRate = number }, LatheScriptError.None),
            "절입" => (s with { StepDown = number }, LatheScriptError.None),
            "안전거리" => (s with { Clearance = number }, LatheScriptError.None),
            "공구폭" => (s with { ToolWidth = number }, LatheScriptError.None),
            "스핀들회전" or "주축회전" => (s with { SpindleRpm = number }, LatheScriptError.None),
            "표면속도" => (s with { SurfaceSpeed = number }, LatheScriptError.None),
            "상한회전" => (s with { MaxRpm = number }, LatheScriptError.None),
            _ => (s, LatheScriptError.UnknownSetting),
        };
    }

    // ── Text helpers ────────────────────────────────────

    /// <summary>A line without its comment, trimmed.</summary>
    private static string Uncomment(string line)
    {
        int hash = line.IndexOf('#');
        return (hash >= 0 ? line[..hash] : line).Trim();
    }

    /// <summary>The first whitespace-separated token of a line.</summary>
    private static string FirstToken(string line)
    {
        int space = line.IndexOfAny([' ', '\t']);
        return space < 0 ? line : line[..space];
    }

    /// <summary>The <c>이름 = 값</c> pairs a step line carries.</summary>
    private static Dictionary<string, string> Values(string line)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        int index = 0;

        while (index < line.Length)
        {
            int equals = line.IndexOf('=', index);

            if (equals < 0)
                break;

            int keyStart = index;

            while (keyStart < equals && char.IsWhiteSpace(line[keyStart]))
                keyStart++;

            int keyEnd = equals;

            while (keyEnd > keyStart && char.IsWhiteSpace(line[keyEnd - 1]))
                keyEnd--;

            int valueStart = equals + 1;

            while (valueStart < line.Length && char.IsWhiteSpace(line[valueStart]))
                valueStart++;

            int valueEnd = valueStart;

            while (valueEnd < line.Length && !char.IsWhiteSpace(line[valueEnd]))
                valueEnd++;

            if (keyEnd > keyStart && valueEnd > valueStart)
                values[line[keyStart..keyEnd]] = line[valueStart..valueEnd];

            index = valueEnd > equals ? valueEnd : equals + 1;
        }

        return values;
    }

    /// <summary>A number written invariantly.</summary>
    private static string N(double value) =>
        (value == 0 ? 0 : value).ToString(NumberFormat, CultureInfo.InvariantCulture);

    /// <summary>A setting's spelling for the two spindle modes.</summary>
    private static string ModeWord(SpindleSpeedMode mode) =>
        mode == SpindleSpeedMode.ConstantSurface ? "표면" : "고정";

    /// <summary>A setting's spelling for the two ways a thread is written.</summary>
    private static string ThreadWord(ThreadMethod method) =>
        method == ThreadMethod.RepeatedPasses ? "반복" : "캔드";

    /// <summary>
    /// Reads the numbers a step line carries, remembering the first thing that was wrong with them —
    /// so a step is one chain of reads and not a check after every one.
    /// </summary>
    private sealed class StepReader(Dictionary<string, string> values)
    {
        /// <summary>The first reason a value could not be read, or <see cref="LatheScriptError.None"/>.</summary>
        public LatheScriptError Error { get; private set; } = LatheScriptError.None;

        /// <summary>Whether the line named the key at all.</summary>
        public bool Has(string key) => values.ContainsKey(key);

        /// <summary>
        /// The number under <paramref name="key"/>, or <paramref name="fallback"/> when it is missing.
        /// A missing key with no fallback, or a value that is not a number, is remembered as the error.
        /// </summary>
        public double Number(string key, double fallback = double.NaN)
        {
            if (Error != LatheScriptError.None)
                return 0;

            if (!values.TryGetValue(key, out string? raw))
            {
                if (double.IsNaN(fallback))
                {
                    Error = LatheScriptError.MissingValue;
                    return 0;
                }

                return fallback;
            }

            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                return value;

            Error = LatheScriptError.BadNumber;
            return 0;
        }

        /// <summary>The whole number under <paramref name="key"/>.</summary>
        internal int Int(string key, int fallback) => (int)Number(key, fallback);

        /// <summary>The text under <paramref name="key"/>, or <c>null</c> when it is not there.</summary>
        public string? Text(string key) => values.TryGetValue(key, out string? value) ? value : null;
    }
}
