/*
 * MillingKeypadField.cs - part of ioSender UI library
 *
 * One number the keypad is filling in: what it is called, and the digits pressed so far.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using CommunityToolkit.Mvvm.ComponentModel;

namespace GrblPilot.UI.Features.Milling;

/// <summary>
/// One box of the console's keypad — a size, a diameter, a depth or a feed — with the digits the
/// operator has pressed into it.
/// </summary>
/// <remarks>
/// The value stays text until "확인" is pressed: half of "12" is not a number yet, and a box that
/// emptied itself while the operator was still typing would be the console second-guessing them.
/// <see cref="Key"/> is what the field is (<c>width</c>, <c>depth</c>…), so the keypad knows which
/// answer to send without reading the label.
/// </remarks>
public sealed partial class MillingKeypadField : ObservableObject
{
    /// <summary>A field with the value it starts from — the one already in the job.</summary>
    /// <param name="key">The field's stable key: <c>width</c>, <c>height</c>, <c>thickness</c>, <c>diameter</c>, <c>depth</c>, <c>feed</c>.</param>
    /// <param name="label">What the operator reads on the field's key.</param>
    /// <param name="text">The number in the box now, as the keypad writes it.</param>
    public MillingKeypadField(string key, string label, string text)
    {
        Key = key;
        Label = label;
        Text = text;
    }

    /// <summary>The field's stable key.</summary>
    public string Key { get; }

    /// <summary>What the operator reads on the field's key.</summary>
    public string Label { get; }

    /// <summary>The id the keypad's field key carries.</summary>
    public string AutomationId => $"milling.key.field.{Key}";

    /// <summary>The digits in the box, as text until they are confirmed.</summary>
    [ObservableProperty]
    private string _text;

    /// <summary>What the field's key says: the name and the value in it.</summary>
    public string Caption => $"{Label} {Text}";

    /// <summary>Whether the digits being typed land in this box.</summary>
    [ObservableProperty]
    private bool _isSelected;

    partial void OnTextChanged(string value) => OnPropertyChanged(nameof(Caption));
}
