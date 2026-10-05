/*
 * NumericFieldViewModel.cs - part of ioSender UI library
 *
 * The arithmetic behind a numeric entry field: parse what was typed, clamp it to the allowed range,
 * and step it by a fixed increment. Shared by every UI head, so it holds no framework types.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace GrblPilot.UI.Controls;

/// <summary>
/// Value, bounds and stepping for one numeric entry field (the replacement for Avalonia's
/// <c>NumericUpDown</c>, which WPF does not have).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Value"/> is the source of truth and is always inside <see cref="Minimum"/>..
/// <see cref="Maximum"/>; <see cref="Text"/> is what the entry box shows. Typing parses as it goes
/// (so a bound field reports its value while the operator types), and text that does not parse leaves
/// the value alone instead of throwing. <see cref="Commit"/> then re-formats the text from the value,
/// which is what makes a clamped or rounded entry visible — the operator sees the number that will be
/// used, not the one they typed.
/// </para>
/// <para>
/// The WPF <c>NumericField</c> control owns one of these and mirrors it through dependency properties;
/// the logic lives here so it can be tested without a window (docs/wpf-migration-design.md §5).
/// </para>
/// </remarks>
public sealed partial class NumericFieldViewModel : ObservableObject
{
    private double _value;
    private double _minimum = double.NegativeInfinity;
    private double _maximum = double.PositiveInfinity;
    private double _increment = 1;
    private int _decimalPlaces;
    private string _text = string.Empty;
    private bool _refreshing;

    /// <summary>A field with no bounds, stepping by one whole unit.</summary>
    public NumericFieldViewModel() => RefreshText();

    /// <summary>Lowest value the field accepts.</summary>
    public double Minimum
    {
        get => _minimum;
        set
        {
            if (SetProperty(ref _minimum, value))
                Reclamp();
        }
    }

    /// <summary>Highest value the field accepts.</summary>
    public double Maximum
    {
        get => _maximum;
        set
        {
            if (SetProperty(ref _maximum, value))
                Reclamp();
        }
    }

    /// <summary>How far <see cref="StepUp"/> and <see cref="StepDown"/> move the value.</summary>
    public double Increment
    {
        get => _increment;
        set => SetProperty(ref _increment, value > 0 ? value : 1);
    }

    /// <summary>Digits shown after the decimal separator.</summary>
    public int DecimalPlaces
    {
        get => _decimalPlaces;
        set
        {
            if (SetProperty(ref _decimalPlaces, value < 0 ? 0 : value))
                RefreshText();
        }
    }

    /// <summary>The value the operator is asking for, always clamped to the bounds.</summary>
    public double Value
    {
        get => _value;
        set
        {
            if (SetProperty(ref _value, Clamp(value)))
                RefreshText();
        }
    }

    /// <summary>
    /// What the entry box shows. Text that parses sets <see cref="Value"/>; text that does not parse
    /// (half-typed "-", a stray letter) is kept as typed and leaves the value untouched. The text is
    /// <b>not</b> rewritten while typing — that would fight the operator (a "1" in a field with one
    /// decimal would become "1.0", and the next keystroke would land behind it). <see cref="Commit"/>
    /// does the rewriting, on leaving the field or on Enter.
    /// </summary>
    public string Text
    {
        get => _text;
        set
        {
            if (!SetProperty(ref _text, value ?? string.Empty) || _refreshing)
                return;

            if (TryParse(value, out double parsed))
                SetValueQuietly(parsed);
        }
    }

    /// <summary>Moves the value up by <see cref="Increment"/>, stopping at <see cref="Maximum"/>.</summary>
    [RelayCommand]
    private void StepUp() => Value += Increment;

    /// <summary>Moves the value down by <see cref="Increment"/>, stopping at <see cref="Minimum"/>.</summary>
    [RelayCommand]
    private void StepDown() => Value -= Increment;

    /// <summary>Shows the value as text: rounding and clamping become visible to the operator.</summary>
    [RelayCommand]
    public void Commit() => RefreshText();

    /// <summary>Rounds the text back to the value, discarding what was typed.</summary>
    public void Revert() => RefreshText();

    /// <summary>
    /// Stores a parsed value without rewriting the text: used while the operator types, so clamping
    /// takes effect on the value without the entry box moving under their fingers.
    /// </summary>
    private void SetValueQuietly(double value)
    {
        double clamped = Clamp(value);

        if (clamped == _value)
            return;

        _value = clamped;
        OnPropertyChanged(nameof(Value));
    }

    /// <summary>The value clamped into the allowed range.</summary>
    public double Clamp(double value)
    {
        if (value < Minimum)
            return Minimum;

        return value > Maximum ? Maximum : value;
    }

    /// <summary>
    /// Parses an entry field's text. The current culture is used first (so a comma decimal separator
    /// works in a culture that writes numbers that way) and the invariant culture second, because
    /// G-code and the settings files are written with a dot.
    /// </summary>
    public static bool TryParse(string? text, out double value)
    {
        value = 0;

        if (string.IsNullOrWhiteSpace(text))
            return false;

        return double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
               || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Formats a value the way the entry box shows it.</summary>
    public static string Format(double value, int decimalPlaces, IFormatProvider provider) =>
        value.ToString("F" + Math.Max(0, decimalPlaces), provider);

    private void Reclamp()
    {
        // Setting the value re-enters through Value, which refreshes the text.
        Value = _value;
    }

    private void RefreshText()
    {
        _refreshing = true;
        Text = Format(Value, DecimalPlaces, CultureInfo.CurrentCulture);
        _refreshing = false;
    }
}
