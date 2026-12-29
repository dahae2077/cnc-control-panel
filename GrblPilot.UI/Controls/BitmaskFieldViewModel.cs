/*
 * BitmaskFieldViewModel.cs - part of GrblPilot UI library
 *
 * Reusable MVVM view model for editing integer bitmasks (multi-select toggles) and
 * exclusive integer enums (radio groups) without forcing operators to compute bit values manually.
 */

using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace GrblPilot.UI.Controls;

/// <summary>
/// A single selectable bit or enum value inside a <see cref="BitmaskFieldViewModel"/>.
/// </summary>
public partial class BitmaskOptionItem : ObservableObject
{
    private readonly Action<BitmaskOptionItem, bool> _onToggled;
    private bool _suppressNotification;

    public BitmaskOptionItem(
        int bitValue,
        string label,
        bool isExclusive,
        string radioGroupName,
        Action<BitmaskOptionItem, bool> onToggled)
    {
        BitValue = bitValue;
        Label = label;
        IsExclusive = isExclusive;
        RadioGroupName = radioGroupName;
        _onToggled = onToggled;
    }

    /// <summary>Numeric bit weight (e.g. 1, 2, 4, 8) or enum value (e.g. 0, 1, 2).</summary>
    public int BitValue { get; }

    /// <summary>Localized display label shown on the toggle or radio option.</summary>
    public string Label { get; set; }

    /// <summary>True when rendered as a mutually exclusive radio option.</summary>
    public bool IsExclusive { get; }

    /// <summary>RadioButton group name ensuring isolation across rows.</summary>
    public string RadioGroupName { get; }

    [ObservableProperty]
    private bool _isChecked;

    [ObservableProperty]
    private bool _isEnabled = true;

    partial void OnIsCheckedChanged(bool value)
    {
        if (_suppressNotification)
            return;

        _onToggled(this, value);
    }

    /// <summary>Updates <see cref="IsChecked"/> programmatically without re-entering the parent.</summary>
    internal void SetCheckedSilently(bool checkedState)
    {
        if (IsChecked == checkedState)
            return;

        _suppressNotification = true;
        try
        {
            IsChecked = checkedState;
        }
        finally
        {
            _suppressNotification = false;
        }
    }
}

/// <summary>
/// Framework-agnostic MVVM controller for integer bitmask and exclusive enum settings.
/// </summary>
public partial class BitmaskFieldViewModel : ObservableObject
{
    private readonly Action<int>? _onValueChanged;
    private bool _updating;

    public BitmaskFieldViewModel(
        IReadOnlyList<(int Value, string Label)> options,
        bool isExclusive,
        int initialValue = 0,
        string? radioGroupName = null,
        Action<int>? onValueChanged = null)
    {
        IsExclusive = isExclusive;
        RadioGroupName = radioGroupName ?? $"bitmask-{Guid.NewGuid():N}";
        _onValueChanged = onValueChanged;

        foreach ((int value, string label) in options)
            Options.Add(new BitmaskOptionItem(value, label, isExclusive, RadioGroupName, OnOptionToggled));

        SetRawValue(initialValue, notifyCallback: false);
    }

    /// <summary>True for radio-group (exclusive enum) mode; false for multi-select bitmask mode.</summary>
    public bool IsExclusive { get; }

    /// <summary>True for multi-select bitmask mode.</summary>
    public bool IsMultiSelect => !IsExclusive;

    /// <summary>Unique group name for radio buttons in exclusive mode.</summary>
    public string RadioGroupName { get; }

    /// <summary>Selectable options displayed by the control.</summary>
    public ObservableCollection<BitmaskOptionItem> Options { get; } = new();

    [ObservableProperty]
    private int _rawValue;

    /// <summary>Formatted numeric mask readout (e.g. <c>= 63</c>).</summary>
    public string ValueBadge => $"= {RawValue.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Updates which bit options are interactive (disabled bits have matching mask bits set).</summary>
    public void SetDisabledMask(int disabledMask)
    {
        foreach (BitmaskOptionItem option in Options)
            option.IsEnabled = option.BitValue == 0 || (disabledMask & option.BitValue) == 0;
    }

    /// <summary>Updates the active value from external text (e.g. controller reload or revert).</summary>
    public void SetValueFromText(string? text)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
            SetRawValue((int)Math.Round(parsed), notifyCallback: false);
        else
            SetRawValue(0, notifyCallback: false);
    }

    /// <summary>Updates <see cref="RawValue"/> and syncs every child option without feedback loops.</summary>
    public void SetRawValue(int value, bool notifyCallback = true)
    {
        if (_updating)
            return;

        _updating = true;
        try
        {
            RawValue = value;
            OnPropertyChanged(nameof(ValueBadge));

            foreach (BitmaskOptionItem option in Options)
            {
                bool shouldCheck = IsExclusive
                    ? option.BitValue == value
                    : option.BitValue != 0 && (value & option.BitValue) == option.BitValue;
                option.SetCheckedSilently(shouldCheck);
            }
        }
        finally
        {
            _updating = false;
        }

        if (notifyCallback)
            _onValueChanged?.Invoke(value);
    }

    private void OnOptionToggled(BitmaskOptionItem item, bool isChecked)
    {
        if (_updating)
            return;

        int nextValue;
        if (IsExclusive)
        {
            if (!isChecked)
                return;

            nextValue = item.BitValue;
        }
        else
        {
            nextValue = isChecked
                ? RawValue | item.BitValue
                : RawValue & ~item.BitValue;
        }

        SetRawValue(nextValue, notifyCallback: true);
    }
}
