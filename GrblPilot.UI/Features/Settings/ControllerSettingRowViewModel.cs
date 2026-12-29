/*
 * ControllerSettingRowViewModel.cs - part of GrblPilot UI library
 *
 * View-ready wrapper around a cloned ControllerSetting exposing the right editor control
 * (TextBox, CheckBox, Bitmask toggle pills, or Radio group) while keeping the underlying
 * ControllerSetting table intact for Save / Export / Import.
 */

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Controls;

namespace GrblPilot.UI.Features.Settings;

/// <summary>
/// Wraps one cloned <see cref="ControllerSetting"/> row for the controller settings dialog.
/// </summary>
public partial class ControllerSettingRowViewModel : ObservableObject
{
    private readonly Func<string, string, string> _localize;
    private bool _syncing;
    private bool _editingValue;
    private string _displayValue = string.Empty;

    public ControllerSettingRowViewModel(
        ControllerSetting setting,
        Func<string, string, string> localize,
        int? axisBitIndex = null)
    {
        Setting = setting;
        _localize = localize;
        AxisBitIndex = axisBitIndex;
        EditorKind = axisBitIndex.HasValue
            ? GrblSettingEditorKind.Boolean
            : GrblSettingCatalog.GetEditorKind(setting.Id, setting.DataType);
        ValueKind = axisBitIndex.HasValue
            ? GrblSettingValueKind.Boolean
            : GrblSettingCatalog.GetValueKind(setting.Id, setting.DataType);
        AllowsNegative = GrblSettingCatalog.AllowsNegativeValue(setting.Id);

        _displayValue = FormatDisplayValue(setting.Value);

        Setting.PropertyChanged += OnModelPropertyChanged;

        if (EditorKind is GrblSettingEditorKind.Bitmask or GrblSettingEditorKind.Enum)
        {
            BuildBitmask();
        }
        else if (EditorKind == GrblSettingEditorKind.Boolean)
        {
            SyncBoolFromSetting();
        }
    }

    /// <summary>Underlying cloned setting object used by Save/Export.</summary>
    public ControllerSetting Setting { get; }

    /// <summary>
    /// When set (<c>0=X .. 5=C</c>), this row projects a single bit of an axis bitmask setting
    /// as a standalone On/Off toggle while keeping the underlying bitmask assembled in <see cref="Setting"/>.
    /// </summary>
    public int? AxisBitIndex { get; }

    /// <summary>True when this row represents one axis bit decomposed from a shared bitmask setting.</summary>
    public bool IsAxisBitProjection => AxisBitIndex.HasValue;

    /// <summary>Editor widget kind rendered for this row.</summary>
    public GrblSettingEditorKind EditorKind { get; }

    /// <summary>Semantic value input type (Integer, Decimal, Text, Boolean, Bitmask, Enum).</summary>
    public GrblSettingValueKind ValueKind { get; }

    /// <summary>Whether the setting accepts negative numbers.</summary>
    public bool AllowsNegative { get; }

    public bool IsIntegerInput => ValueKind == GrblSettingValueKind.Integer;
    public bool IsDecimalInput => ValueKind == GrblSettingValueKind.Decimal;

    public bool IsTextEditor => EditorKind == GrblSettingEditorKind.Text;
    public bool IsBooleanEditor => EditorKind == GrblSettingEditorKind.Boolean;
    public bool IsBitmaskOrEnumEditor => EditorKind is GrblSettingEditorKind.Bitmask or GrblSettingEditorKind.Enum;

    private static readonly string[] AxisLetters = ["X", "Y", "Z", "A", "B", "C"];

    public int Id => Setting.Id;

    public string Name
    {
        get
        {
            if (AxisBitIndex is int bit && bit >= 0 && bit < AxisLetters.Length)
            {
                string letter = AxisLetters[bit];
                string axisLabel = _localize($"Setting_AxisGroup_{letter}", $"{letter} Axis");
                return $"{axisLabel} {Setting.Name}";
            }

            return Setting.Name;
        }
    }
    public string Unit => IsBitmaskOrEnumEditor || IsBooleanEditor ? string.Empty : Setting.Unit;
    public string Description => Setting.Description;

    public bool IsDirty
    {
        get
        {
            if (AxisBitIndex is int bit)
            {
                int mask = 1 << bit;
                bool currentBit = (ParseInt(Setting.Value) & mask) != 0;
                bool loadedBit = (ParseInt(Setting.LoadedValue) & mask) != 0;
                return currentBit != loadedBit;
            }

            return Setting.IsDirty;
        }
    }

    public string Value
    {
        get => _displayValue;
        set
        {
            if (_displayValue == value)
                return;

            _displayValue = value;
            _editingValue = true;
            try
            {
                Setting.Value = value;
            }
            finally
            {
                _editingValue = false;
            }
            OnPropertyChanged();
        }
    }

    /// <summary>Reusable bitmask/radio editor view model when applicable.</summary>
    public BitmaskFieldViewModel? Bitmask { get; private set; }

    [ObservableProperty]
    private bool _boolValue;

    /// <summary>Whether the editor for this row is currently interactive (e.g. false for static IP fields under DHCP).</summary>
    [ObservableProperty]
    private bool _isEnabled = true;

    /// <summary>Localized checkbox caption (On/Off).</summary>
    public string BoolLabel => BoolValue
        ? _localize("Settings_Bool_On", "On")
        : _localize("Settings_Bool_Off", "Off");

    partial void OnBoolValueChanged(bool value)
    {
        OnPropertyChanged(nameof(BoolLabel));

        if (_syncing)
            return;

        _syncing = true;
        try
        {
            if (AxisBitIndex is int bit)
            {
                int mask = 1 << bit;
                int current = ParseInt(Setting.Value);
                int updated = value ? (current | mask) : (current & ~mask);
                Setting.Value = updated.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                Setting.Value = value ? "1" : "0";
            }
        }
        finally
        {
            _syncing = false;
        }

        OnPropertyChanged(nameof(IsDirty));
    }

    /// <summary>Reverts this row back to the value the controller originally reported.</summary>
    public void Revert()
    {
        if (AxisBitIndex is int bit)
        {
            int mask = 1 << bit;
            bool loadedBit = (ParseInt(Setting.LoadedValue) & mask) != 0;
            int current = ParseInt(Setting.Value);
            int updated = loadedBit ? (current | mask) : (current & ~mask);
            Setting.Value = updated.ToString(CultureInfo.InvariantCulture);
            SyncEditorFromSetting();
            OnPropertyChanged(nameof(IsDirty));
            return;
        }

        if (!Setting.IsDirty)
            return;

        Setting.Value = Setting.LoadedValue;
        SyncEditorFromSetting();
    }

    /// <summary>Refreshes localized display properties after a culture change.</summary>
    public void RefreshLocalization()
    {
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Unit));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(BoolLabel));

        if (Bitmask is not null)
        {
            IReadOnlyList<GrblSettingOption> options = GrblSettingCatalog.GetOptions(Setting.Id);
            for (int i = 0; i < options.Count && i < Bitmask.Options.Count; i++)
                Bitmask.Options[i].Label = _localize(options[i].LabelKey, options[i].EnglishLabel);
            // Force refresh of the option list items so labels repaint immediately.
            BuildBitmask();
            OnPropertyChanged(nameof(Bitmask));
        }
    }

    private void BuildBitmask()
    {
        var options = GrblSettingCatalog.GetOptions(Setting.Id)
            .Select(opt => (opt.Value, _localize(opt.LabelKey, opt.EnglishLabel)))
            .ToList();

        int initial = ParseInt(Setting.Value);
        Bitmask = new BitmaskFieldViewModel(
            options,
            isExclusive: EditorKind == GrblSettingEditorKind.Enum,
            initialValue: initial,
            radioGroupName: $"setting-enum-{Setting.Id}",
            onValueChanged: OnBitmaskValueChanged);
    }

    private void OnBitmaskValueChanged(int newValue)
    {
        if (_syncing)
            return;

        _syncing = true;
        try
        {
            Setting.Value = newValue.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ControllerSetting.Value))
        {
            if (!_editingValue)
            {
                _displayValue = FormatDisplayValue(Setting.Value);
                OnPropertyChanged(nameof(Value));
            }
            SyncEditorFromSetting();
            if (AxisBitIndex.HasValue)
                OnPropertyChanged(nameof(IsDirty));
        }
        else if (e.PropertyName == nameof(ControllerSetting.IsDirty))
        {
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    private void SyncEditorFromSetting()
    {
        if (_syncing)
            return;

        if (EditorKind == GrblSettingEditorKind.Boolean)
            SyncBoolFromSetting();
        else if (Bitmask is not null)
            Bitmask.SetValueFromText(Setting.Value);
    }

    private void SyncBoolFromSetting()
    {
        _syncing = true;
        try
        {
            if (AxisBitIndex is int bit)
                BoolValue = (ParseInt(Setting.Value) & (1 << bit)) != 0;
            else
                BoolValue = ParseInt(Setting.Value) != 0;
            OnPropertyChanged(nameof(BoolLabel));
        }
        finally
        {
            _syncing = false;
        }
    }

    /// <summary>Unsubscribes from the underlying <see cref="ControllerSetting"/> model.</summary>
    public void Detach() => Setting.PropertyChanged -= OnModelPropertyChanged;

    /// <summary>
    /// Formats controller-reported numeric values cleanly for display:
    /// strips trailing fractional zeros from integers (e.g. <c>"16.00000"</c> → <c>"16"</c>)
    /// and unnecessary trailing zeros from decimals (e.g. <c>"800.00000"</c> → <c>"800"</c>,
    /// <c>"253.45000"</c> → <c>"253.45"</c>).
    /// </summary>
    private string FormatDisplayValue(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;

        if (ValueKind == GrblSettingValueKind.Integer &&
            double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double intCandidate) &&
            Math.Abs(intCandidate - Math.Truncate(intCandidate)) < 1e-9)
        {
            return ((long)Math.Round(intCandidate)).ToString(CultureInfo.InvariantCulture);
        }

        if (ValueKind == GrblSettingValueKind.Decimal &&
            raw.Contains('.') &&
            double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
        {
            return raw.TrimEnd('0').TrimEnd('.');
        }

        return raw;
    }

    private static int ParseInt(string? text)
    {
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
            return (int)Math.Round(value);

        return 0;
    }
}
