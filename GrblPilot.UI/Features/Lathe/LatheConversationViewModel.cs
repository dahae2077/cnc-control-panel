/*
 * LatheConversationViewModel.cs - part of ioSender UI library
 *
 * The console's talk: the operator's Korean line, read into a step and said back.
 *
 * v0.02 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Lathe;

/// <summary>
/// The conversation the console has with its operator: one line in, one sentence back, and the step
/// the line named.
/// </summary>
/// <remarks>
/// <para>
/// This is the console's front door. The operator types what they want in the words they use at the
/// machine ("외경 16 30", "나사 M16 길이 15"), <see cref="ILatheCommandParser"/> reads it into a step,
/// and <see cref="ILatheNarrator"/> says back what was understood — so a misreading is seen before a
/// cut is taken rather than after it.
/// </para>
/// <para>
/// Three things are answered from the tables rather than the parser. A thread is looked up by its name
/// ("M16" is the coarse M16×2), so nobody has to remember a pitch; a material ("재질 알루미늄") is
/// handed back as a preset for the console to apply; and a line that takes a step back out ("지워",
/// "2번 지워", "전부 지워") is read as an <see cref="LatheChatIntent"/>. Everything the console cannot
/// answer is said plainly — it asks again rather than guessing, and it names the material or the
/// numbers it needs instead of the word it could not place.
/// </para>
/// <para>
/// The conversation owns no sequence and no settings: it reads a line against the settings it is
/// handed and gives back <see cref="LatheChatOutcome"/>. The console owns the steps, which is what
/// keeps one owner for the list the palette, the script and the talk all edit.
/// </para>
/// </remarks>
public partial class LatheConversationViewModel : ObservableObject
{
    private readonly ILatheCommandParser _parser;
    private readonly ILatheNarrator _narrator;
    private readonly ILatheLibrary _library;
    private readonly ILocalizationService? _localization;

    /// <summary>
    /// The examples "도움" gives: one word of the console's vocabulary, and a line that uses it. They
    /// are the console's own Korean words — the parser knows no others — so they travel with the code
    /// rather than with the dictionary, and a word that is missing a size is answered with its own
    /// example instead of a generic one.
    /// </summary>
    private static readonly (string Word, string Sample)[] Examples =
    [
        ("단면", "단면 0.5"),
        ("외경", "외경 20 16 30"),
        ("단차", "단차 12 10"),
        ("홈", "홈 16 10 3"),
        ("절단", "절단 15"),
        ("내경", "내경 10 16 20"),
        ("나사", "나사 M16 15"),
        ("재질", "재질 알루미늄"),
        ("급속", "급속 X 20 Z 5"),
        ("이송", "이송 X 20 Z 5"),
        ("공구", "공구 2"),
        ("스핀들", "스핀들 800"),
        ("정지", "정지"),
        ("대기", "대기 2"),
        ("메모", "메모 첫 면"),
    ];

    /// <summary>
    /// How many known words "도움" puts on one line — the same reason the samples run one to a line:
    /// in the narrow chat panel one dotted line of fourteen words wraps into a block a turner cannot
    /// find a word in.
    /// </summary>
    private const int WordsPerLine = 3;

    /// <summary>The words that put a step back out, as a turner says them — "지워", "지워줘", "지우세요".</summary>
    private static readonly string[] CorrectionStems = ["지워", "지우", "삭제", "취소", "되돌"];

    /// <summary>The words that make a correction the whole list's, not the last step's.</summary>
    private static readonly string[] AllWords = ["전부", "전체", "모두", "다", "싹"];

    /// <summary>The words a material is named with — "재질 알루미늄", "재료는 황동".</summary>
    private static readonly string[] MaterialWords = ["재질", "재료", "소재", "소재질"];

    /// <summary>The particles that stand alone between a word and its sizes ("외경 은 16 30").</summary>
    private static readonly string[] Fillers = ["은", "는", "이", "가", "을", "를", "로", "으로", "좀"];

    /// <summary>
    /// Builds the conversation on the parser that reads a line, the narrator that says it back, and
    /// the two tables that fill a thread's pitch and a material's speeds.
    /// </summary>
    public LatheConversationViewModel(ILatheCommandParser parser, ILatheNarrator narrator,
                                      ILatheLibrary library, ILocalizationService? localization = null)
    {
        _parser = parser ?? throw new ArgumentNullException(nameof(parser));
        _narrator = narrator ?? throw new ArgumentNullException(nameof(narrator));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _localization = localization;

        Answer(Text("Lathe_ChatGreeting",
            "무엇을 깎을까요? 말로 하세요 — 콘솔이 단계로 바꿔 그대로 되읽어 드립니다."));
    }

    /// <summary>What the operator typed, and has not sent yet.</summary>
    [ObservableProperty]
    private string _command = string.Empty;

    /// <summary>Everything said so far, oldest first.</summary>
    public ObservableCollection<LatheChatLine> Lines { get; } = [];

    /// <summary>Whether anything has been said yet — the view scrolls when it has.</summary>
    private bool HasLines => Lines.Count > 0;

    /// <summary>
    /// The one line that says how to start — a couple of examples, not the bare vocabulary: a turner
    /// who has never seen the console reads "외경 16 30" and knows what to type. It is the way in,
    /// not the list: "도움" hands back every word, so this line stays one line under the box.
    /// </summary>
    public string Help => Text("Lathe_ChatHint",
        "예: 단면 0.5 · 외경 16 30 — '도움'이면 쓸 수 있는 말 전부.");

    /// <summary>
    /// The whole vocabulary with an example of each, and the words that take a step back out — the
    /// answer to "도움", and the only place the full list is said. The examples run one word to a
    /// line, and the known words three to a line, so neither is a block a turner cannot find their
    /// word in.
    /// </summary>
    public string Vocabulary =>
        Text("Lathe_ChatHelpFormat", "쓸 수 있는 말 전부 —")
        + "\n" + string.Join("\n", Examples.Select(example => example.Sample))
        + "\n\n" + string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatHelpWordsFormat", "아는 말 — {0}"),
            string.Join("\n", InRows(_parser.Keywords, WordsPerLine)))
        + "\n" + Text("Lathe_ChatHelpFix", "고치기 — 마지막 지워 · 2번 지워 · 전부 지워, 또는 되돌리기 버튼.");

    /// <summary>The words in rows of <paramref name="perLine"/>, each row one line, dotted like a list.</summary>
    private static IEnumerable<string> InRows(IReadOnlyList<string> words, int perLine) =>
        words.Chunk(perLine).Select(row => string.Join(" · ", row));

    /// <summary>Takes the typed line away without saying it.</summary>
    [RelayCommand]
    private void Forget() => Command = string.Empty;

    /// <summary>
    /// Records a line the operator said, for a word the console answers itself rather than through the
    /// parser (the job it kept from the last session).
    /// </summary>
    /// <param name="text">What the operator said.</param>
    public void Record(string text) => Lines.Add(new LatheChatLine { Text = text, IsOperator = true });

    /// <summary>Says something as the console, for an answer the console makes without parsing a step.</summary>
    /// <param name="text">What the console says.</param>
    public void Announce(string text) => Answer(text);

    /// <summary>
    /// Reads one line into the console: answers it, and gives back the step, material or correction it
    /// named. Public so a scenario can talk to the console the way the operator does, without a text
    /// box in the way.
    /// </summary>
    /// <param name="line">What the operator said.</param>
    /// <param name="settings">The console's settings, which a line that names nothing of its own falls back on.</param>
    public LatheChatOutcome Submit(string line, LatheParameters settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string said = (line ?? string.Empty).Trim();

        Lines.Add(new LatheChatLine { Text = said, IsOperator = true });
        Command = string.Empty;

        if (said.Length == 0)
        {
            Answer(Text("Lathe_ChatEmpty", "무엇을 깎을지 말해 주세요 — 예: 외경 16 30, 도움."));
            return LatheChatOutcome.Unread();
        }

        if (IsHelp(said))
        {
            Answer(Vocabulary);
            return LatheChatOutcome.Unread();
        }

        // A correction is the console's to answer: only it knows how many steps there are, so the line
        // is handed back and the console says what it took out.
        if (Correction(said) is LatheChatOutcome correction)
            return correction;

        LatheChatOutcome material = Material(said, out bool isMaterialLine);

        if (isMaterialLine)
            return material;

        if (IsBareNumbers(said))
        {
            Answer(Text("Lathe_ChatNeedWord",
                "무엇을 할지 먼저 말해 주세요 — 숫자만으로는 알 수 없습니다. 예: 외경 16 30."));
            return LatheChatOutcome.Unread();
        }

        LatheCommandResult result = _parser.Parse(said, settings);

        if (result.Step is not LatheStep step)
        {
            Answer(Reason(result.Error, said));
            return LatheChatOutcome.Unread();
        }

        LatheStep refined = Thread(step, said);

        Answer(_narrator.Step(refined, settings));
        return LatheChatOutcome.FromStep(refined);
    }

    // ── What the console answers ────────────────────────

    /// <summary>Adds the console's own line.</summary>
    private void Answer(string text)
    {
        Lines.Add(new LatheChatLine { Text = text });
        OnPropertyChanged(nameof(HasLines));
    }

    /// <summary>The reason a line could not be read, said as a turner would hear it.</summary>
    private string Reason(LatheCommandError error, string said) => error switch
    {
        LatheCommandError.Empty => Text("Lathe_ChatEmpty", "무엇을 깎을지 말해 주세요 — 예: 외경 16 30, 도움."),

        LatheCommandError.UnknownWord => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatUnknownFormat", "'{0}' 는 모르는 말입니다. '도움'이라고 하면 쓸 수 있는 말을 보여 드립니다."),
            FirstWord(said)),

        _ => string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatMissingFormat", "'{0}'에 숫자가 모자랍니다 — 예: {1}."), FirstWord(said), Example(FirstWord(said))),
    };

    /// <summary>Whether the line asks for the console's vocabulary.</summary>
    private static bool IsHelp(string said) => FirstWord(said) is "도움" or "도움말" or "도와" or "도와줘" or "?" or "help"
        or "HELP" or "Help";

    /// <summary>Whether the line is only sizes — a turner who said "16 30" before saying what to cut.</summary>
    private static bool IsBareNumbers(string said) =>
        double.TryParse(FirstWord(said), NumberStyles.Float, CultureInfo.InvariantCulture, out _);

    /// <summary>
    /// A "재질 …" line: answers it, and says whether it was one at all. A material the table does not
    /// have is named as such with the grades it does have — "재질 놋쇠" must not come back as "모르는
    /// 말", which sends the operator looking for a word that was in fact understood.
    /// </summary>
    private LatheChatOutcome Material(string said, out bool isMaterialLine)
    {
        isMaterialLine = false;

        string[] words = said.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (words.Length == 0 || !IsMaterialWord(words[0]))
            return LatheChatOutcome.Unread();

        isMaterialLine = true;

        string? name = words.Skip(1).FirstOrDefault(word => !Fillers.Contains(word, StringComparer.Ordinal));

        if (name is null)
        {
            Answer(string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_ChatMaterialNeedsNameFormat", "어떤 재질인지 말해 주세요 — 아는 재질: {0}."),
                KnownMaterials));
            return LatheChatOutcome.Unread();
        }

        if (_library.FindMaterial(name) is not LatheMaterialPreset material)
        {
            Answer(string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_ChatUnknownMaterialFormat", "'{0}' 재질은 표에 없습니다 — 아는 재질: {1}."),
                name, KnownMaterials));
            return LatheChatOutcome.Unread();
        }

        Answer(string.Format(CultureInfo.CurrentCulture,
            Text("Lathe_ChatMaterialFormat", "{0}(으)로 맞춥니다 — 표면속도 {1} m/min, 이송 {2}, 절입 {3}."),
            material.Name, Number(material.SurfaceSpeed), Number(material.FeedRate), Number(material.StepDown)));

        return LatheChatOutcome.FromMaterial(material);
    }

    /// <summary>The material grades the console has speeds for, as a line to read.</summary>
    private string KnownMaterials => string.Join(" · ", _library.Materials.Select(material => material.Name));

    /// <summary>
    /// A line that takes a step back out, or <c>null</c> when the line is about a cut. "지워" is the
    /// last step, "2번 지워" a numbered one, and "전부 지워" the whole list; a note is a note, so
    /// "메모 지워" stays one.
    /// </summary>
    private static LatheChatOutcome? Correction(string said)
    {
        string[] words = said.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (words.Length is 0 or > 3 || words[0] is "메모" or "비고" or "노트")
            return null;

        if (!words.Any(word => CorrectionStems.Any(stem => word.StartsWith(stem, StringComparison.Ordinal))))
            return null;

        if (words.Any(word => AllWords.Contains(word, StringComparer.Ordinal)))
            return LatheChatOutcome.ForClear();

        foreach (string word in words)
        {
            if (StepNumber(word) is int number)
                return LatheChatOutcome.ForRemove(number);
        }

        return LatheChatOutcome.ForUndo();
    }

    /// <summary>The step a word names: "2" or "2번".</summary>
    private static int? StepNumber(string word)
    {
        string digits = word.EndsWith('번') ? word[..^1] : word;

        return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) && number > 0
            ? number
            : null;
    }

    /// <summary>
    /// A thread's pitch from the table when the line buys it by name: "M16" is the coarse thread, and
    /// no operator should have to remember that it is 2.0.
    /// </summary>
    private LatheStep Thread(LatheStep step, string said)
    {
        if (step.Type != LatheStepType.Threading)
            return step;

        string? word = ThreadWord(said);

        if (word is null || _library.FindThread(word) is not LatheThread thread)
            return step;

        return step with { TargetDiameter = thread.Diameter, Pitch = thread.Pitch };
    }

    /// <summary>The thread name in a line — the word that starts with M and a digit (M16, M16x1.5).</summary>
    private static string? ThreadWord(string said) => said
        .Split([' ', ',', '\t'], StringSplitOptions.RemoveEmptyEntries)
        .FirstOrDefault(word => word.Length > 1 &&
                                (word[0] == 'M' || word[0] == 'm') &&
                                char.IsAsciiDigit(word[1]));

    /// <summary>The example a word is said with, for a line that left its sizes out.</summary>
    private static string Example(string word) =>
        Examples.FirstOrDefault(example => example.Word == word).Sample ?? word;

    /// <summary>The first word of what the operator said — what the console did not understand.</summary>
    private static string FirstWord(string said) =>
        said.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? said;

    /// <summary>Whether a word names a material — "재질", or "재질은" with its particle still on.</summary>
    private static bool IsMaterialWord(string word) =>
        MaterialWords.Contains(word, StringComparer.Ordinal) ||
        MaterialWords.Contains(Bare(word), StringComparer.Ordinal);

    /// <summary>A word with a trailing particle taken off — "재질은" is "재질".</summary>
    private static string Bare(string word)
    {
        string? particle = Fillers
            .OrderByDescending(filler => filler.Length)
            .FirstOrDefault(filler => word.Length > filler.Length &&
                                      word.EndsWith(filler, StringComparison.Ordinal));

        return particle is null ? word : word[..^particle.Length];
    }

    /// <summary>A size as the conversation writes it.</summary>
    private static string Number(double value) =>
        (value == 0 ? 0 : value).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A UI string in the operator's language.</summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
