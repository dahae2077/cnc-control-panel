/*
 * LatheConversationViewModel.cs - part of ioSender UI library
 *
 * The console's talk: the operator's Korean line, read into a step and said back.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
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
/// Two things are answered from the tables rather than the parser. A thread is looked up by its name
/// ("M16" is the coarse M16×2), so nobody has to remember a pitch; a material ("재질 알루미늄") is
/// handed back as a preset for the console to apply. Everything the console cannot answer is said
/// plainly — it asks again rather than guessing.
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

    /// <summary>The one line that says what can be said — the console's own vocabulary.</summary>
    public string Help => string.Format(CultureInfo.CurrentCulture,
        Text("Lathe_ChatHelpFormat", "이렇게 말해 보세요 — {0}"),
        string.Join(" · ", _parser.Keywords));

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
    /// Reads one line into the console: answers it, and gives back the step or material it named.
    /// Public so a scenario can talk to the console the way the operator does, without a text box in
    /// the way.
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
            Answer(Help);
            return LatheChatOutcome.Unread();
        }

        if (Material(said) is LatheMaterialPreset material)
        {
            Answer(string.Format(CultureInfo.CurrentCulture,
                Text("Lathe_ChatMaterialFormat",
                    "{0}로 맞춥니다 — 표면속도 {1} m/min, 이송 {2}, 절입 {3}."),
                material.Name, Number(material.SurfaceSpeed), Number(material.FeedRate),
                Number(material.StepDown)));
            return LatheChatOutcome.FromMaterial(material);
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

        _ => Text("Lathe_ChatMissing", "숫자가 모자랍니다 — 예: 외경 16 길이 30."),
    };

    /// <summary>Whether the line asks for the console's vocabulary.</summary>
    private static bool IsHelp(string said) =>
        said is "도움" or "도움말" or "?" or "help" or "HELP" or "Help";

    /// <summary>Whether the line names a material, and which one.</summary>
    private LatheMaterialPreset? Material(string said)
    {
        string[] words = said.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (words.Length != 2 || (words[0] != "재질" && words[0] != "소재질" && words[0] != "재료"))
            return null;

        return _library.FindMaterial(words[1]);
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

    /// <summary>The first word of what the operator said — what the console did not understand.</summary>
    private static string FirstWord(string said) =>
        said.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? said;

    /// <summary>A size as the conversation writes it.</summary>
    private static string Number(double value) =>
        (value == 0 ? 0 : value).ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A UI string in the operator's language.</summary>
    private string Text(string key, string fallback) => _localization?.GetString(key, fallback) ?? fallback;
}
