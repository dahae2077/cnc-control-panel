/*
 * LatheCommandParser.cs - part of ioSender Core library
 *
 * The operator's Korean line read into one step.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Lathe;

/// <inheritdoc />
/// <remarks>
/// <para>
/// A line is one word the console knows, then what the step needs: sizes as plain numbers, in
/// millimetres, optionally with a unit (<c>mm</c>, <c>초</c>, <c>rpm</c>) and optionally named
/// (<c>길이 30</c>, <c>폭 3</c>, <c>피치 1.5</c>, <c>X 20</c>, <c>Z 5</c>). Anything else it says — the
/// particle in "20에서 16까지", "깎아줘" — is ignored, because a turner speaks in sentences and the
/// numbers are what the step is made of.
/// </para>
/// <para>
/// Free numbers are read in the order the word's own form writes them, so the two spellings agree:
/// <c>외경 20 16 30</c> is the same step as <c>외경 시작 = 20 끝 = 16 길이 = 30</c>. A size that is
/// missing falls back to the sequence's settings where that is the turner's own default (the depth of
/// a facing cut, the length of a cut, the pitch of a thread), and is reported where it cannot be
/// (<see cref="LatheCommandError.MissingValue"/>) — a bore with no finished size is not guessed at.
/// </para>
/// </remarks>
public sealed class LatheCommandParser : ILatheCommandParser
{
    /// <summary>The words the console understands, and the step each one makes.</summary>
    private static readonly (LatheStepType Type, string[] Words)[] Vocabulary =
    [
        (LatheStepType.Facing, ["단면", "면", "앞면", "단면절삭"]),
        (LatheStepType.Turning, ["외경", "외경절삭", "황삭", "정삭"]),
        (LatheStepType.Profiling, ["단차", "어깨", "계단"]),
        (LatheStepType.Grooving, ["홈", "홈절단", "홈파기"]),
        (LatheStepType.Grooving, ["절단", "파팅", "자르기"]),
        (LatheStepType.Boring, ["내경", "보링"]),
        (LatheStepType.Threading, ["나사", "나사절삭", "탭"]),
        (LatheStepType.ToolChange, ["공구", "툴", "공구교체"]),
        (LatheStepType.Rapid, ["급속", "급속이동", "G0"]),
        (LatheStepType.Feed, ["이송", "절삭이송", "G1"]),
        (LatheStepType.SpindleOn, ["스핀들", "주축", "회전", "M3"]),
        (LatheStepType.SpindleOff, ["스핀들정지", "주축정지", "정지", "M5"]),
        (LatheStepType.Dwell, ["대기", "멈춤", "쉼", "G4"]),
        (LatheStepType.Comment, ["메모", "비고", "노트"]),
    ];

    /// <summary>The words that cut the work off — a groove taken to the centre.</summary>
    private static readonly string[] PartingWords = ["절단", "파팅", "자르기"];

    private static readonly Dictionary<string, LatheStepType> ByWord = Vocabulary
        .SelectMany(entry => entry.Words.Select(word => (word, entry.Type)))
        .ToDictionary(pair => pair.word, pair => pair.Type, StringComparer.Ordinal);

    /// <inheritdoc />
    public IReadOnlyList<string> Keywords { get; } =
    [
        "단면", "외경", "단차", "홈", "절단", "내경", "나사",
        "공구", "급속", "이송", "스핀들", "정지", "대기", "메모",
    ];

    /// <inheritdoc />
    public LatheCommandResult Parse(string line, LatheParameters settings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(settings);

        string text = Clean(line);

        if (text.Length == 0)
            return LatheCommandResult.Invalid(LatheCommandError.Empty);

        string word = FirstToken(text, out string tail);

        if (!ByWord.TryGetValue(word, out LatheStepType type))
        {
            // A turner says "외경은 16 30": the particle rides on the word rather than standing
            // between it and its sizes.
            string bare = Bare(word);

            if (bare == word || !ByWord.TryGetValue(bare, out type))
                return LatheCommandResult.Invalid(LatheCommandError.UnknownWord);

            word = bare;
        }

        return Build(type, word, tail, settings);
    }

    /// <summary>One line's step, or the reason there is none.</summary>
    private static LatheCommandResult Build(LatheStepType type, string word, string tail,
                                            LatheParameters settings) => type switch
    {
        LatheStepType.Facing => Facing(new Reading(tail), settings),
        LatheStepType.Turning => Turning(new Reading(tail), settings),
        LatheStepType.Profiling => Profiling(new Reading(tail), settings),
        LatheStepType.Grooving => Grooving(new Reading(tail), word, settings),
        LatheStepType.Boring => Boring(new Reading(tail), settings),
        LatheStepType.Threading => Threading(new Reading(tail), settings),
        LatheStepType.Rapid or LatheStepType.Feed => Move(new Reading(tail), type),
        LatheStepType.SpindleOn => SpindleOn(new Reading(tail)),
        LatheStepType.SpindleOff => LatheCommandResult.Valid(LatheStep.SpindleOff()),
        LatheStepType.ToolChange => ToolChange(new Reading(tail)),
        LatheStepType.Dwell => Dwell(new Reading(tail)),
        _ => LatheCommandResult.Valid(LatheStep.Comment(Comment(tail))),
    };

    /// <summary>The tool to change to: its number, named or bare.</summary>
    private static LatheCommandResult ToolChange(Reading reading)
    {
        if (reading.IsMissing)
            return Missing();

        return reading.Value("번호", 0) is double number && number >= 1
            ? LatheCommandResult.Valid(LatheStep.ToolChange((int)number))
            : Missing();
    }

    // ── The cuts ────────────────────────────────────────

    /// <summary>A facing cut; a line with no depth takes the setting's own.</summary>
    private static LatheCommandResult Facing(Reading reading, LatheParameters settings)
    {
        if (reading.IsMissing)
            return Missing();

        double depth = reading.Value("깊이", 0) ?? settings.Depth;

        return depth > 0
            ? LatheCommandResult.Valid(LatheStep.Facing(depth))
            : Missing();
    }

    /// <summary>
    /// Turning: two sizes are a taper, one size is the bar brought down to it, and the length is the
    /// third number or the setting's own.
    /// </summary>
    private static LatheCommandResult Turning(Reading reading, LatheParameters settings)
    {
        if (reading.IsMissing)
            return Missing();

        double? start = reading.Named("시작");
        double? end = reading.Named("끝");
        double? length = reading.Named("길이");

        if (reading.Named("지름") is double said)
        {
            // One size named: the bar is brought down to it, with the length after it if there is one.
            start ??= settings.StockDiameter;
            end ??= said;
            length ??= reading.Free(0);
        }
        else if (start is null && end is null)
        {
            if (reading.Free(0) is not double size)
                return Missing();

            if (reading.Free(1) is double far && reading.Free(2) is double third)
            {
                // Three numbers speak for themselves: two sizes and a length.
                start = size;
                end = far;
                length ??= third;
            }
            else if (reading.HasRange && reading.Free(1) is double rangeEnd)
            {
                // "20에서 16까지": a taper, its length the setting's unless it is given.
                start = size;
                end = rangeEnd;
            }
            else if (reading.Free(1) is double reach)
            {
                // Two numbers without a range: the size wanted, then the length to take it over.
                start = settings.StockDiameter;
                end = size;
                length ??= reach;
            }
            else
            {
                // One size means the bar is brought down to it.
                start = settings.StockDiameter;
                end = size;
            }
        }

        start ??= end;
        end ??= start;
        length ??= settings.Length;

        if (start is not double near || end is not double finished || length is not double cut)
            return Missing();

        if (near <= 0 || finished <= 0 || cut <= 0)
            return Missing();

        return LatheCommandResult.Valid(LatheStep.Turning(near, finished, cut));
    }

    /// <summary>A step turned for a length, its shoulder left standing.</summary>
    private static LatheCommandResult Profiling(Reading reading, LatheParameters settings)
    {
        if (reading.IsMissing)
            return Missing();

        double? diameter = reading.Named("지름");
        double? length = reading.Named("길이");
        int free = 0;

        diameter ??= reading.Free(free++);
        length ??= reading.Free(free);

        if (diameter is not double step || step <= 0)
            return Missing();

        double reach = length ?? settings.Length;

        return reach > 0
            ? LatheCommandResult.Valid(LatheStep.Profiling(step, reach))
            : Missing();
    }

    /// <summary>
    /// A groove, or a parting cut: the length is where it is cut and the diameter how deep. Free
    /// numbers are the length, then the diameter, then the width.
    /// </summary>
    private static LatheCommandResult Grooving(Reading reading, string word, LatheParameters settings)
    {
        if (reading.IsMissing)
            return Missing();

        bool parting = PartingWords.Contains(word, StringComparer.Ordinal);

        double? core = parting ? 0 : reading.Named("지름");
        double? length = reading.Named("길이");
        double? width = reading.Named("폭");
        int free = 0;

        length ??= reading.Free(free++);

        if (!parting)
            core ??= reading.Free(free++);

        width ??= reading.Free(free);

        if (length is not double reach || reach <= 0)
            return Missing();

        if (core is not double diameter || diameter < 0)
            return Missing();

        return LatheCommandResult.Valid(LatheStep.Grooving(diameter, reach, width ?? settings.ToolWidth));
    }

    /// <summary>A bore: the hole that is there, the hole wanted, and how deep.</summary>
    private static LatheCommandResult Boring(Reading reading, LatheParameters settings)
    {
        if (reading.IsMissing)
            return Missing();

        double? start = reading.Named("시작");
        double? target = reading.Named("지름");
        double? length = reading.Named("길이");
        int free = 0;

        start ??= reading.Free(free++);
        target ??= reading.Free(free++);
        length ??= reading.Free(free);

        double hole = start ?? settings.StartDiameter;
        double reach = length ?? settings.Length;

        if (target is not double diameter || diameter <= hole || reach <= 0)
            return Missing();

        return LatheCommandResult.Valid(LatheStep.Boring(hole, diameter, reach));
    }

    /// <summary>A thread: its size, pitch, length and how many passes it is taken in.</summary>
    private static LatheCommandResult Threading(Reading reading, LatheParameters settings)
    {
        if (reading.IsMissing)
            return Missing();

        double? diameter = reading.Named("지름");
        double? pitch = reading.Named("피치");
        double? length = reading.Named("길이");
        double? passes = reading.Named("패스");
        int free = 0;

        diameter ??= reading.Free(free++);
        pitch ??= reading.Free(free++);
        length ??= reading.Free(free++);
        passes ??= reading.Free(free);

        if (diameter is not double size || size <= 0)
            return Missing();

        double threadPitch = pitch ?? settings.Pitch;
        double reach = length ?? settings.Length;
        int count = (int)(passes ?? settings.ThreadPasses);

        if (threadPitch <= 0 || reach <= 0 || count <= 0)
            return Missing();

        return LatheCommandResult.Valid(LatheStep.Threading(size, threadPitch, reach, count));
    }

    // ── The moves and the steps between the cuts ────────

    /// <summary>A move needs the axis it goes to — a bare number is not guessed at.</summary>
    private static LatheCommandResult Move(Reading reading, LatheStepType type)
    {
        if (reading.IsMissing)
            return Missing();

        double? x = reading.Named("X");
        double? z = reading.Named("Z");

        if (x is null && z is null)
            return Missing();

        return LatheCommandResult.Valid(type == LatheStepType.Rapid
            ? LatheStep.Rapid(x, z)
            : LatheStep.Feed(x, z));
    }

    /// <summary>The spindle: its own speed when it names one, and the direction it turns.</summary>
    private static LatheCommandResult SpindleOn(Reading reading)
    {
        if (reading.IsMissing)
            return Missing();

        double rpm = reading.Value("회전수", 0) ?? 0;
        return LatheCommandResult.Valid(LatheStep.SpindleOn(rpm, !reading.IsReverse));
    }

    /// <summary>A wait; a line with no seconds waits one.</summary>
    private static LatheCommandResult Dwell(Reading reading)
    {
        if (reading.IsMissing)
            return Missing();

        double seconds = reading.Value("초", 0) ?? 1;

        return seconds > 0
            ? LatheCommandResult.Valid(LatheStep.Dwell(seconds))
            : Missing();
    }

    /// <summary>A note, in the operator's own words — everything after the word.</summary>
    private static string Comment(string tail) => tail.Trim().TrimStart(':', '—', '-', '·').Trim();

    private static LatheCommandResult Missing() => LatheCommandResult.Invalid(LatheCommandError.MissingValue);

    // ── Text helpers ────────────────────────────────────

    /// <summary>A line without its comment, its tabs and its runs of spaces.</summary>
    private static string Clean(string line)
    {
        int hash = line.IndexOf('#');
        string text = (hash >= 0 ? line[..hash] : line).Replace('\t', ' ').Trim();

        while (text.Contains("  ", StringComparison.Ordinal))
            text = text.Replace("  ", " ", StringComparison.Ordinal);

        return text;
    }

    /// <summary>The line's first word, and the rest of the line.</summary>
    private static string FirstToken(string text, out string tail)
    {
        int space = text.IndexOf(' ');

        if (space < 0)
        {
            tail = string.Empty;
            return text;
        }

        tail = text[(space + 1)..].Trim();
        return text[..space];
    }

    /// <summary>The particles that may still be stuck to the first word — "외경은", "나사를".</summary>
    private static readonly string[] Particles = ["으로", "은", "는", "이", "가", "을", "를", "로", "만", "도"];

    /// <summary>A word with its trailing particle taken off, or the word itself when it has none.</summary>
    private static string Bare(string word)
    {
        string? particle = Particles
            .OrderByDescending(particle => particle.Length)
            .FirstOrDefault(particle => word.Length > particle.Length &&
                                        word.EndsWith(particle, StringComparison.Ordinal));

        return particle is null ? word : word[..^particle.Length];
    }

    /// <summary>
    /// What a token is: a size's name, a filler word (particles and units), or nothing.
    /// </summary>
    private static string? KeyOf(string token) => token.ToLowerInvariant() switch
    {
        "x" => "X",
        "z" => "Z",
        "길이" => "길이",
        "지름" or "직경" or "파이" or "ø" => "지름",
        "폭" => "폭",
        "피치" => "피치",
        "패스" or "회" => "패스",
        "깊이" => "깊이",
        "초" => "초",
        "회전수" or "속도" or "rpm" or "알피엠" => "회전수",
        "번호" or "번" => "번호",
        "시작" => "시작",
        "끝" => "끝",
        "에서" or "까지" or "부터" or "mm" or "밀리" or "로" or "으로" or "에" or "를" or "을"
            or "은" or "는" or "이" or "가" or "좀" or "해줘" or "해" or "줘" or "깎아줘" => string.Empty,
        _ => null,
    };

    /// <summary>Units and particles that cling to a number a turner types: "20mm", "16까지", "2초".</summary>
    private static readonly string[] Suffixes =
    [
        "에서", "까지", "부터", "으로", "가량", "정도", "밀리", "패스", "회전", "rpm",
        "mm", "초", "분", "개", "날", "도", "로", "에", "씩",
    ];

    /// <summary>
    /// A number a token holds, with its unit and its particle taken off and a diameter mark allowed —
    /// "Ø16", "16까지", "30mm" and "2초" all read as the number they carry.
    /// </summary>
    private static bool TryNumber(string token, out double value)
    {
        value = 0;

        string text = token.Trim();

        if (text.Length > 0 && (text[0] == 'Ø' || text[0] == 'ø'))
            text = text[1..];

        bool stripped = true;

        while (stripped)
        {
            stripped = false;

            foreach (string suffix in Suffixes)
            {
                if (text.Length <= suffix.Length ||
                    !text.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                text = text[..^suffix.Length];
                stripped = true;
                break;
            }
        }

        return text.Length > 0 &&
               double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>An axis written with its number attached — <c>X20</c>, <c>Z-5</c>.</summary>
    private static bool TryAxis(string token, out string axis, out double value)
    {
        axis = string.Empty;
        value = 0;

        if (token.Length < 2)
            return false;

        char head = char.ToLowerInvariant(token[0]);

        if (head != 'x' && head != 'z')
            return false;

        axis = head == 'x' ? "X" : "Z";
        return TryNumber(token[1..], out value);
    }

    /// <summary>
    /// A thread written the way it is bought — <c>M16x1.5</c>, <c>M16×1.5</c> — or its bare size,
    /// <c>M16</c>, whose pitch is the sequence's.
    /// </summary>
    private static bool TryThread(string token, out double diameter, out double pitch)
    {
        diameter = 0;
        pitch = double.NaN;

        if (token.Length < 2 || (token[0] != 'M' && token[0] != 'm'))
            return false;

        int split = token.IndexOfAny(['×', 'x', 'X', '*']);

        if (split < 0)
            return TryNumber(token[1..], out diameter);

        return TryNumber(token[1..split], out diameter) && TryNumber(token[(split + 1)..], out pitch);
    }

    /// <summary>
    /// One line's tail read into the sizes it names and the ones it merely lists, so a step's own
    /// builder asks for "the length" without caring which of the two ways it was said.
    /// </summary>
    private sealed class Reading
    {
        private readonly Dictionary<string, double> _named = new(StringComparer.Ordinal);
        private readonly List<double> _free = [];

        /// <summary>Reads the tail's tokens: a thread, a named size, or a free number.</summary>
        public Reading(string tail)
        {
            HasRange = tail.Contains("에서", StringComparison.Ordinal) ||
                       tail.Contains("까지", StringComparison.Ordinal) ||
                       tail.Contains('→') || tail.Contains('~');
            IsReverse = tail.Contains('역');

            string[] tokens = tail.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            for (int index = 0; index < tokens.Length; index++)
            {
                string token = tokens[index];

                if (TryAxis(token, out string axis, out double at))
                {
                    _named[axis] = at;
                    continue;
                }

                if (TryThread(token, out double diameter, out double pitch))
                {
                    _named["지름"] = diameter;

                    if (!double.IsNaN(pitch))
                        _named["피치"] = pitch;

                    continue;
                }

                string? key = KeyOf(token);

                if (key is { Length: 0 })
                    continue;

                if (key is null)
                {
                    if (TryNumber(token, out double number))
                        _free.Add(number);

                    continue;
                }

                // A named size whose number is not there is what the line was missing — the operator
                // said "길이" and stopped, and the console has to ask rather than cut a guess.
                if (index + 1 < tokens.Length && TryNumber(tokens[index + 1], out double value))
                {
                    _named[key] = value;
                    index++;
                }
                else
                {
                    IsMissing = true;
                }
            }
        }

        /// <summary>Whether a size was named without a number.</summary>
        internal bool IsMissing { get; set; }

        /// <summary>Whether the line said a range — "20에서 16까지" — rather than two loose sizes.</summary>
        internal bool HasRange { get; }

        /// <summary>Whether the line asked for the spindle to turn anticlockwise.</summary>
        internal bool IsReverse { get; }

        /// <summary>The number named <paramref name="key"/>, if it was named.</summary>
        public double? Named(string key) => _named.TryGetValue(key, out double value) ? value : null;

        /// <summary>The <paramref name="index"/>th number that was listed rather than named.</summary>
        public double? Free(int index) => index >= 0 && index < _free.Count ? _free[index] : null;

        /// <summary>A size named <paramref name="key"/>, or else the one listed in its place.</summary>
        public double? Value(string key, int freeIndex) => Named(key) ?? Free(freeIndex);
    }
}
