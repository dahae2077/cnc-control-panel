/*
 * HangulComposer.cs - part of GrblPilot Core library
 *
 * Pure C# Dubeolsik (두벌식) Hangul automata for the touch-mode virtual keyboard.
 * Supports initial/medial/final jamo, compound vowels, compound finals,
 * dokkaebibul liaison (연음), jamo-level backspace, and shifted double jamo.
 */

namespace GrblPilot.Core.Input;

/// <summary>
/// Stateful Dubeolsik (두벌식) Hangul syllable composer.
/// Feed single jamo characters via <see cref="InputJamo"/> and call <see cref="Backspace"/>
/// to peel back one jamo at a time. Call <see cref="GetDisplayText"/> for the full text
/// including the currently composing syllable.
/// </summary>
public sealed class HangulComposer
{
    private const int HangulBase = 0xAC00;
    private const int MedialCount = 21;
    private const int FinalCount = 28;

    private static readonly char[] Initials =
    [
        'ㄱ', 'ㄲ', 'ㄴ', 'ㄷ', 'ㄸ', 'ㄹ', 'ㅁ', 'ㅂ', 'ㅃ', 'ㅅ',
        'ㅆ', 'ㅇ', 'ㅈ', 'ㅉ', 'ㅊ', 'ㅋ', 'ㅌ', 'ㅍ', 'ㅎ'
    ];

    private static readonly char[] Medials =
    [
        'ㅏ', 'ㅐ', 'ㅑ', 'ㅒ', 'ㅓ', 'ㅔ', 'ㅕ', 'ㅖ', 'ㅗ', 'ㅘ',
        'ㅙ', 'ㅚ', 'ㅛ', 'ㅜ', 'ㅝ', 'ㅞ', 'ㅟ', 'ㅠ', 'ㅡ', 'ㅢ', 'ㅣ'
    ];

    private static readonly char[] Finals =
    [
        '\0', 'ㄱ', 'ㄲ', 'ㄳ', 'ㄴ', 'ㄵ', 'ㄶ', 'ㄷ', 'ㄹ', 'ㄺ',
        'ㄻ', 'ㄼ', 'ㄽ', 'ㄾ', 'ㄿ', 'ㅀ', 'ㅁ', 'ㅂ', 'ㅄ', 'ㅅ',
        'ㅆ', 'ㅇ', 'ㅈ', 'ㅊ', 'ㅋ', 'ㅌ', 'ㅍ', 'ㅎ'
    ];

    private static readonly Dictionary<(int First, int Second), int> CompoundVowels = new()
    {
        [(8, 0)] = 9,   // ㅗ + ㅏ = ㅘ
        [(8, 1)] = 10,  // ㅗ + ㅐ = ㅙ
        [(8, 20)] = 11, // ㅗ + ㅣ = ㅚ
        [(13, 4)] = 14, // ㅜ + ㅓ = ㅝ
        [(13, 5)] = 15, // ㅜ + ㅔ = ㅞ
        [(13, 20)] = 16,// ㅜ + ㅣ = ㅟ
        [(18, 20)] = 19 // ㅡ + ㅣ = ㅢ
    };

    private static readonly Dictionary<int, (int First, int Second)> SplitVowels =
        CompoundVowels.ToDictionary(kv => kv.Value, kv => kv.Key);

    private static readonly Dictionary<(int FirstFinal, int NextConsonant), int> CompoundFinals = new()
    {
        [(1, 19)] = 3,   // ㄱ + ㅅ = ㄳ
        [(4, 22)] = 5,   // ㄴ + ㅈ = ㄵ
        [(4, 27)] = 6,   // ㄴ + ㅎ = ㄶ
        [(8, 1)] = 9,    // ㄹ + ㄱ = ㄺ
        [(8, 16)] = 10,  // ㄹ + ㅁ = ㄻ
        [(8, 17)] = 11,  // ㄹ + ㅂ = ㄼ
        [(8, 19)] = 12,  // ㄹ + ㅅ = ㄽ
        [(8, 25)] = 13,  // ㄹ + ㅌ = ㄾ
        [(8, 26)] = 14,  // ㄹ + ㅍ = ㄿ
        [(8, 27)] = 15,  // ㄹ + ㅎ = ㅀ
        [(17, 19)] = 18, // ㅂ + ㅅ = ㅄ
    };

    private static readonly Dictionary<int, (int FirstFinal, int SecondConsonant)> SplitFinals =
        CompoundFinals.ToDictionary(kv => kv.Value, kv => kv.Key);

    private readonly List<char> _committed = [];
    private int _cho = -1;
    private int _jung = -1;
    private int _jong = 0;

    /// <summary>Gets whether there is an in-progress composing syllable.</summary>
    public bool IsComposing => _cho >= 0 || _jung >= 0;

    /// <summary>Gets the full display string (committed text + active composing syllable).</summary>
    public string GetDisplayText()
    {
        string committed = new(_committed.ToArray());
        if (!IsComposing)
            return committed;

        return committed + RenderComposing();
    }

    /// <summary>Initializes the composer with existing text (committed as-is).</summary>
    public void Reset(string? initialText = null)
    {
        _committed.Clear();
        _cho = -1;
        _jung = -1;
        _jong = 0;
        if (!string.IsNullOrEmpty(initialText))
            _committed.AddRange(initialText);
    }

    /// <summary>Commits any active composing syllable into the committed buffer.</summary>
    public void Flush()
    {
        if (!IsComposing)
            return;

        _committed.Add(RenderComposing());
        _cho = -1;
        _jung = -1;
        _jong = 0;
    }

    /// <summary>Appends a non-Hangul character (space, digit, punctuation, Latin letter), flushing composition first.</summary>
    public void InputLiteral(char ch)
    {
        Flush();
        _committed.Add(ch);
    }

    /// <summary>Processes a single Hangul jamo character (consonant or vowel).</summary>
    public void InputJamo(char jamo)
    {
        int choIdx = Array.IndexOf(Initials, jamo);
        int jungIdx = Array.IndexOf(Medials, jamo);

        if (choIdx >= 0)
        {
            HandleConsonant(jamo, choIdx);
        }
        else if (jungIdx >= 0)
        {
            HandleVowel(jungIdx);
        }
        else
        {
            InputLiteral(jamo);
        }
    }

    /// <summary>Deletes one jamo from the composing syllable, or one character from the committed buffer.</summary>
    public void Backspace()
    {
        if (!IsComposing)
        {
            if (_committed.Count > 0)
                _committed.RemoveAt(_committed.Count - 1);
            return;
        }

        if (_jong > 0)
        {
            if (SplitFinals.TryGetValue(_jong, out var split))
                _jong = split.FirstFinal;
            else
                _jong = 0;
            return;
        }

        if (_jung >= 0)
        {
            if (SplitVowels.TryGetValue(_jung, out var split))
                _jung = split.First;
            else
                _jung = -1;
            return;
        }

        _cho = -1;
    }

    private void HandleConsonant(char jamo, int choIdx)
    {
        // Starting fresh
        if (!IsComposing)
        {
            _cho = choIdx;
            _jung = -1;
            _jong = 0;
            return;
        }

        // Only a vowel was entered previously → commit it and start a new syllable
        if (_cho < 0 && _jung >= 0)
        {
            Flush();
            _cho = choIdx;
            return;
        }

        // Only initial consonant so far → commit it and start a new one
        if (_jung < 0)
        {
            Flush();
            _cho = choIdx;
            return;
        }

        int finalIdx = Array.IndexOf(Finals, jamo);

        // No final consonant yet → attach if valid final (ㅃ, ㄸ, ㅉ cannot be final)
        if (_jong == 0)
        {
            if (finalIdx > 0)
            {
                _jong = finalIdx;
            }
            else
            {
                Flush();
                _cho = choIdx;
            }
            return;
        }

        // Already has a final consonant → try compound final
        if (finalIdx > 0 && CompoundFinals.TryGetValue((_jong, finalIdx), out int compound))
        {
            _jong = compound;
            return;
        }

        // Otherwise commit current syllable and start new one with this consonant
        Flush();
        _cho = choIdx;
    }

    private void HandleVowel(int jungIdx)
    {
        // Starting fresh with standalone vowel
        if (!IsComposing)
        {
            _cho = -1;
            _jung = jungIdx;
            _jong = 0;
            return;
        }

        // Standalone vowel already → try combining or commit and start new vowel
        if (_cho < 0 && _jung >= 0)
        {
            if (CompoundVowels.TryGetValue((_jung, jungIdx), out int combinedStandalone))
            {
                _jung = combinedStandalone;
                return;
            }
            Flush();
            _jung = jungIdx;
            return;
        }

        // Initial consonant waiting for vowel
        if (_jung < 0)
        {
            _jung = jungIdx;
            return;
        }

        // Syllable has initial + vowel, no final → try compound vowel
        if (_jong == 0)
        {
            if (CompoundVowels.TryGetValue((_jung, jungIdx), out int combined))
            {
                _jung = combined;
                return;
            }
            Flush();
            _jung = jungIdx;
            return;
        }

        // Dokkaebibul liaison (연음): split final consonant and carry it over as next syllable's initial
        int carriedConsonantCharIndex;
        if (SplitFinals.TryGetValue(_jong, out var split))
        {
            _jong = split.FirstFinal;
            carriedConsonantCharIndex = split.SecondConsonant;
        }
        else
        {
            carriedConsonantCharIndex = _jong;
            _jong = 0;
        }

        char carriedChar = Finals[carriedConsonantCharIndex];
        int nextCho = Array.IndexOf(Initials, carriedChar);

        Flush();
        _cho = nextCho;
        _jung = jungIdx;
        _jong = 0;
    }

    private char RenderComposing()
    {
        if (_cho >= 0 && _jung >= 0)
            return (char)(HangulBase + (_cho * MedialCount + _jung) * FinalCount + _jong);

        if (_cho >= 0)
            return Initials[_cho];

        return Medials[_jung];
    }
}
