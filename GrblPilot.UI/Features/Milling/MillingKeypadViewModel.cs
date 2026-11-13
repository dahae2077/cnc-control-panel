/*
 * MillingKeypadViewModel.cs - part of ioSender UI library
 *
 * The screen's number keys: digits, a decimal point, "지우기" and "확인" — the whole of the console's
 * typing, because a touch panel has no keyboard.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// The console's keypad: the boxes the current question asks for, the digits being pressed, and one
/// <see cref="Confirmed"/> when the operator says the numbers are right.
/// </summary>
/// <remarks>
/// <para>
/// The keypad knows nothing about milling: it is handed the boxes to fill (with the values the job
/// already holds) and reports the numbers in order. The console is what decides whether they are a
/// stock, a cutter, a depth or a feed — so the same keys serve every step that takes a number, and
/// no negative sign is ever needed (depths are given as positive millimetres and the program makes
/// them −Z).
/// </para>
/// <para>
/// <see cref="IsOpen"/> is false when the question on screen takes no numbers: the keys are not
/// greyed out under a question they cannot answer, they are not there at all.
/// </para>
/// </remarks>
public sealed partial class MillingKeypadViewModel : ObservableObject
{
    /// <summary>How many digits a box may hold — enough for "1234.567", short of a mis-press running away.</summary>
    private const int MaxDigits = 8;

    /// <summary>The boxes the question on screen is asking for, in the order they are confirmed.</summary>
    public ObservableCollection<MillingKeypadField> Fields { get; } = [];

    /// <summary>Raised with the numbers, in field order, when "확인" is pressed.</summary>
    public event EventHandler<IReadOnlyList<double>>? Confirmed;

    /// <summary>The box the digits are going into, or null when the keypad is closed.</summary>
    [ObservableProperty]
    private MillingKeypadField? _field;

    /// <summary>Whether "확인" found a box that is not a number (the panel says so).</summary>
    [ObservableProperty]
    private bool _invalid;

    /// <summary>Whether the question on screen takes numbers at all.</summary>
    public bool IsOpen => Fields.Count > 0;

    /// <summary>
    /// Asks for a set of numbers, starting each box from the value the job already holds, so the
    /// operator changes one number rather than typing three.
    /// </summary>
    /// <param name="fields">The boxes: key, label and the value to start from.</param>
    public void Offer(params (string Key, string Label, double Value)[] fields)
    {
        Fields.Clear();

        foreach ((string key, string label, double value) in fields)
            Fields.Add(new MillingKeypadField(key, label, MillingConsoleSpeech.N(value)));

        Invalid = false;
        Field = Fields.FirstOrDefault();
        OnPropertyChanged(nameof(IsOpen));
    }

    /// <summary>Puts the keys away — the question on screen is answered with words, not numbers.</summary>
    public void Close()
    {
        if (Fields.Count == 0)
            return;

        Fields.Clear();
        Field = null;
        Invalid = false;
        OnPropertyChanged(nameof(IsOpen));
    }

    /// <summary>Presses a digit key.</summary>
    /// <param name="digit">One digit, 0–9.</param>
    [RelayCommand]
    private void Digit(string? digit)
    {
        if (Field is not { } field || string.IsNullOrEmpty(digit) || digit.Length != 1 || !char.IsAsciiDigit(digit[0]))
            return;

        if (field.Text.Length >= MaxDigits)
            return;

        field.Text = field.Text == "0" ? digit : field.Text + digit;
        Invalid = false;
    }

    /// <summary>Presses the decimal point — once per box.</summary>
    [RelayCommand]
    private void Dot()
    {
        if (Field is not { } field || field.Text.Contains('.') || field.Text.Length >= MaxDigits)
            return;

        field.Text += ".";
        Invalid = false;
    }

    /// <summary>Presses "지우기": the box goes back to zero, not empty.</summary>
    [RelayCommand]
    private void Clear()
    {
        if (Field is not { } field)
            return;

        field.Text = "0";
        Invalid = false;
    }

    /// <summary>Chooses the box the digits land in.</summary>
    /// <param name="key">The field's key (see <see cref="MillingKeypadField.Key"/>).</param>
    [RelayCommand]
    private void Select(string? key)
    {
        MillingKeypadField? field = Fields.FirstOrDefault(candidate => candidate.Key == key);

        if (field is not null)
            Field = field;
    }

    /// <summary>
    /// Presses "확인": every box must be a positive number, and then the numbers are reported in
    /// order. A box that is not is left selected so the operator sees where to look.
    /// </summary>
    [RelayCommand]
    private void Confirm()
    {
        if (Fields.Count == 0)
            return;

        var values = new List<double>(Fields.Count);

        foreach (MillingKeypadField field in Fields)
        {
            if (!TryRead(field.Text, out double value) || value <= 0)
            {
                Field = field;
                Invalid = true;
                return;
            }

            values.Add(value);
        }

        Invalid = false;
        Confirmed?.Invoke(this, values);
    }

    /// <summary>A box's text as a number — a point may be typed as a comma on a numeric keypad.</summary>
    private static bool TryRead(string text, out double value) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    partial void OnFieldChanged(MillingKeypadField? value)
    {
        foreach (MillingKeypadField field in Fields)
            field.IsSelected = ReferenceEquals(field, value);
    }
}
