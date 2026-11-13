/*
 * MillingConsolePadViewModel.cs - part of ioSender UI library
 *
 * The console's hands: the keys the operator presses — an answer, a digit, a jog — and the band that
 * says which of the eight steps is on screen.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Milling;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// Everything on the console that is pressed rather than said: the answer board's keys, the number
/// keypad, the jog keys of ③, the emergency stop, and the eight-step band.
/// </summary>
/// <remarks>
/// <para>
/// The conversation itself is <see cref="MillingConsoleViewModel"/>'s — which question comes next and
/// what an answer means. This is the other half of the same screen: it turns a press into one of the
/// console's calls and keeps the keys that are on offer in step with the question. Splitting it that
/// way is what keeps the console's own file about the conversation (it had already reached the size
/// where a second job does not belong in it).
/// </para>
/// <para>
/// The keypad is offered by the question, not by the step: ① asks for three sizes, ② for a diameter
/// and ⑤ for a depth and a feed, so the boxes change with the prompt and are prefilled from the job —
/// see <see cref="OfferNumbers"/>. Jog keys appear only where moving is allowed (③), because a jog
/// key under a question about material would be a button that refuses.
/// </para>
/// </remarks>
public sealed partial class MillingConsolePadViewModel : ObservableObject
{
    /// <summary>The band's signs, in step order.</summary>
    private static readonly string[] Signs = ["①", "②", "③", "④", "⑤", "⑥", "⑦", "⑧"];

    /// <summary>The default feed a keypad starting value falls back to, in millimetres per minute.</summary>
    private const double DefaultFeed = 300;

    /// <summary>The default depth a keypad starting value falls back to, in millimetres.</summary>
    private const double DefaultDepth = 1;

    private readonly MillingConsoleViewModel _console;

    /// <summary>The pads for a console: the keys follow its question from here on.</summary>
    /// <param name="console">The conversation whose prompt decides which keys are on offer.</param>
    public MillingConsolePadViewModel(MillingConsoleViewModel console)
    {
        _console = console ?? throw new ArgumentNullException(nameof(console));

        Keypad = new MillingKeypadViewModel();
        Keypad.Confirmed += (_, values) => Take(values);

        _console.PropertyChanged += (_, changed) =>
        {
            switch (changed.PropertyName)
            {
                case nameof(MillingConsoleViewModel.Prompt):
                    Refresh();
                    break;

                case nameof(MillingConsoleViewModel.JogStep):
                    OnPropertyChanged(nameof(JogStepText));
                    break;
            }
        };

        Refresh();
    }

    /// <summary>The number keypad the question on screen is asking through.</summary>
    public MillingKeypadViewModel Keypad { get; }

    /// <summary>The eight steps, as the band above the talk draws them.</summary>
    [ObservableProperty]
    private IReadOnlyList<MillingBandStep> _band = [];

    /// <summary>Whether the long help line is showing.</summary>
    [ObservableProperty]
    private bool _helpOpen;

    /// <summary>Whether the question on screen takes numbers, so the keypad is on screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeysWanted))]
    private bool _numbersWanted;

    /// <summary>Whether the operator may move the machine now, so the jog keys are on screen.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(KeysWanted))]
    private bool _jogWanted;

    /// <summary>
    /// Whether the question on screen has keys beside it at all. ⑥ to ⑧ are answered with the big words
    /// alone, and an empty card standing where the keypad was reads as a panel that failed to load.
    /// </summary>
    public bool KeysWanted => NumbersWanted || JogWanted;

    /// <summary>The distances the jog keys offer, in millimetres.</summary>
    public IReadOnlyList<double> JogSteps { get; } = [0.1, 0.5, 1, 5, 10];

    /// <summary>The distance the jog keys are moving by now, said as a sentence.</summary>
    public string JogStepText => $"지금 {MillingConsoleSpeech.N(_console.JogStep)}mm씩 움직입니다.";

    // ── The presses ─────────────────────────────────────

    /// <summary>Presses one of the answer board's keys.</summary>
    /// <param name="key">The choice's key (see <see cref="MillingChoice.Key"/>).</param>
    [RelayCommand]
    private async Task Answer(string? key)
    {
        if (string.IsNullOrEmpty(key))
            return;

        try
        {
            await _console.AnswerAsync(key);
        }
        catch (OperationCanceledException)
        {
            // The answer was abandoned (the screen is closing): the console already said where it stands.
        }
    }

    /// <summary>Presses a jog key: <c>X+</c>, <c>X-</c>, <c>Y+</c>, <c>Y-</c>, <c>Z+</c> or <c>Z-</c>.</summary>
    /// <param name="spec">The axis and the direction.</param>
    [RelayCommand]
    private async Task Jog(string? spec)
    {
        if (spec is not { Length: 2 })
            return;

        try
        {
            await _console.JogAsync(char.ToUpperInvariant(spec[0]), spec[1] == '+');
        }
        catch (OperationCanceledException)
        {
            // A jog that was abandoned moved nowhere the operator has not already been told about.
        }
    }

    /// <summary>Chooses how far the jog keys move.</summary>
    /// <param name="millimetres">The distance in millimetres, as the key carries it.</param>
    [RelayCommand]
    private void SetJogStep(double millimetres) => _console.SetJogStep(millimetres);

    /// <summary>Shows or hides the long help line.</summary>
    [RelayCommand]
    private void ToggleHelp() => HelpOpen = !HelpOpen;

    /// <summary>The big red key: the run stops where it stands, wherever the conversation is.</summary>
    [RelayCommand]
    private Task Emergency() => _console.EmergencyStopAsync();

    // ── What the question offers ────────────────────────

    /// <summary>Catches the band and the keys up with the question that has just come on screen.</summary>
    private void Refresh()
    {
        int step = _console.StepIndex;

        Band = _console.StepNames
            .Select((name, index) => new MillingBandStep(
                Signs[Math.Min(index, Signs.Length - 1)], name,
                IsDone: index < step, IsNow: index == step,
                AutomationId: $"milling.band.{index + 1}"))
            .ToList();

        NumbersWanted = _console.Prompt is MillingPrompt.Stock or MillingPrompt.Tool or MillingPrompt.Advice;
        JogWanted = _console.Prompt is MillingPrompt.Origin or MillingPrompt.OriginZ;

        OfferNumbers();
        OnPropertyChanged(nameof(JogStepText));
    }

    /// <summary>The boxes the current question fills, starting from the numbers the job already holds.</summary>
    private void OfferNumbers()
    {
        switch (_console.Prompt)
        {
            case MillingPrompt.Stock:
                Keypad.Offer(
                    ("width", "가로", _console.Stock.Width),
                    ("height", "세로", _console.Stock.Height),
                    ("thickness", "두께", _console.Stock.Thickness));
                return;

            case MillingPrompt.Tool:
                Keypad.Offer(("diameter", "날 지름", _console.Tool.Diameter));
                return;

            case MillingPrompt.Advice when _console.Parameters is MillingParameters parameters:
                Keypad.Offer(
                    ("depth", "깊이", parameters.Depth > 0 ? parameters.Depth : DefaultDepth),
                    ("feed", "이송", parameters.FeedRate > 0 ? parameters.FeedRate : DefaultFeed));
                return;

            default:
                Keypad.Close();
                return;
        }
    }

    /// <summary>Sends the keypad's numbers to the question that asked for them.</summary>
    /// <param name="values">The numbers, in field order.</param>
    private void Take(IReadOnlyList<double> values)
    {
        switch (_console.Prompt)
        {
            case MillingPrompt.Stock when values.Count == 3:
                _console.EnterStock(values[0], values[1], values[2]);
                break;

            case MillingPrompt.Tool when values.Count == 1:
                _console.EnterTool(values[0]);
                break;

            case MillingPrompt.Advice when values.Count == 2:
                _console.EnterDepth(values[0]);
                _console.EnterFeed(values[1]);
                break;

            default:
                return;
        }

        // ⑤ keeps its own prompt, so the boxes are refreshed here rather than by the prompt changing.
        OfferNumbers();
    }
}
