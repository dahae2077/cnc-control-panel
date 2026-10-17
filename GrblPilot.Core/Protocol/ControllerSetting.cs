/*
 * ControllerSetting.cs - part of ioSender Core library
 *
 * One controller setting with its metadata, in protocol-neutral terms. A protocol builds these
 * from whatever its own settings dump looks like (Grbl's $ES/$$/$EG lines, a custom frame, …).
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.ComponentModel;
using System.Globalization;

namespace GrblPilot.Core.Protocol;

/// <summary>
/// A single controller setting: its identifier, its metadata and its current value. What the
/// settings panel displays, edits, exports and writes back.
/// </summary>
/// <remarks>
/// <para>
/// "Changed" means <b>differs from the value the controller reported</b>, not "the setter ran". The
/// two are not the same, and the difference is what makes the panel usable: filling a setting from a
/// dump assigns its value through the same property an operator types into, so a flag set by the
/// setter alone marked the whole table edited the moment it was read.
/// </para>
/// <para>
/// The baseline moves with <see cref="AcceptChanges"/> — the settings panel calls it once the
/// controller has taken the value — and travels with <see cref="Clone"/>, so a panel can edit a copy
/// without touching the object the controller's answer is cached in. A setting the controller has no
/// value for at all (one read out of a file) says so with <see cref="MarkForWrite"/>.
/// </para>
/// </remarks>
public class ControllerSetting : INotifyPropertyChanged
{
    private string _value = string.Empty;

    /// <summary>The value the controller last reported, which a change is measured against.</summary>
    private string _loadedValue = string.Empty;

    /// <summary>Set for a row the controller has no value of its own for, so it is a change regardless.</summary>
    private bool _writeRequested;

    private bool _isDirty;

    public ControllerSetting()
    {
        Name = string.Empty;
        EnglishName = string.Empty;
        Min = double.NaN;
        Max = double.NaN;
    }

    /// <summary>Minimal setting: an identifier and a value, with no metadata.</summary>
    public ControllerSetting(int id, string value)
    {
        Id = id;
        _value = value;
        _loadedValue = value;
        Name = string.Empty;
        EnglishName = string.Empty;
        Unit = string.Empty;
        DataType = ControllerSettingDataType.FLOAT;
        Format = string.Empty;
        Min = double.NaN;
        Max = double.NaN;
    }

    public int Id { get; set; }
    public int GroupId { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public string Name { get; set; }
    public string EnglishName { get; set; }

    /// <summary>
    /// The setting's value as text. Assigning one formats a float to the setting's own format, so
    /// what is written back to the controller looks like what it reported.
    /// </summary>
    /// <remarks>
    /// The assignment announces the value and the changed state, which the settings panel follows:
    /// its Save button is live exactly while some row is a change waiting to be written.
    /// </remarks>
    public string Value
    {
        get => _value;
        set
        {
            value ??= string.Empty;

            if (DataType == ControllerSettingDataType.FLOAT && !string.IsNullOrEmpty(Format))
            {
                if (float.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture, out float fval))
                {
                    string fmt = Format;
                    if (fmt.StartsWith(NumberFormatInfo.CurrentInfo.NegativeSign))
                        fmt = fmt.Substring(1);
                    value = fval.ToString(fmt, CultureInfo.InvariantCulture);
                }
            }
            if (_value == value)
                return;

            _value = value;
            SetChanged(_writeRequested || !string.Equals(_value, _loadedValue, StringComparison.Ordinal));
            OnPropertyChanged(nameof(Value));
        }
    }

    /// <summary>
    /// The value the controller reported, which <see cref="Value"/> is compared with. Setting the
    /// value back to this makes the row clean again.
    /// </summary>
    public string LoadedValue => _loadedValue;

    public string Unit { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public ControllerSettingDataType DataType { get; set; }

    /// <summary>The lowest value the controller accepts, or <see cref="double.NaN"/> when it named none.</summary>
    public double Min { get; set; }

    /// <summary>The highest value the controller accepts, or <see cref="double.NaN"/> when it named none.</summary>
    public double Max { get; set; }

    public double MinValue => Min;
    public double MaxValue => Max;

    // §9 — `$$` 는 설정의 최소/최대만 보고하고 기본값은 보고하지 않는다(grblHAL `$ES` 도 이름·단위·범위까지다).
    // 그래서 기본값은 알 수 없음(NaN)이고, 이 자리는 호출자가 없다.
    public double DefaultValue => double.NaN;
    public bool AllowNull { get; set; }
    public bool RebootRequired { get; set; }
    public string Description { get; set; } = string.Empty;

    /// <summary>Whether the row is a change waiting to be written to the controller.</summary>
    public bool IsDirty
    {
        get => _isDirty;
        private set => SetChanged(value);
    }

    /// <summary>
    /// Take the value in hand as the controller's own: the row is clean from here on, and the value
    /// in force is what a later edit is measured against.
    /// </summary>
    public void AcceptChanges()
    {
        _loadedValue = _value;
        _writeRequested = false;
        IsDirty = false;
    }

    /// <summary>
    /// Say that this row is to be written whatever its value — how a setting out of a file comes in.
    /// The controller has no value of its own for it, so there is nothing for the row to be measured
    /// against and it stays a change until it has been written.
    /// </summary>
    public void MarkForWrite()
    {
        _writeRequested = true;
        IsDirty = true;
    }

    /// <summary>
    /// A copy carrying the metadata and the baseline, for a consumer that edits settings rather than
    /// reads them.
    /// </summary>
    /// <remarks>
    /// The list a protocol hands back is cached per link, and the machine model reads the very same
    /// objects off it. A panel that typed into them would move a value the controller has not been
    /// told about — and "restore" would re-read the edit rather than the controller's answer.
    /// </remarks>
    public ControllerSetting Clone()
    {
        var copy = new ControllerSetting(Id, _value)
        {
            GroupId = GroupId,
            GroupName = GroupName,
            Name = Name,
            EnglishName = EnglishName,
            Unit = Unit,
            Format = Format,
            DataType = DataType,
            Min = Min,
            Max = Max,
            AllowNull = AllowNull,
            RebootRequired = RebootRequired,
            Description = Description,
            _writeRequested = _writeRequested,
        };

        copy.IsDirty = IsDirty;
        return copy;
    }

    /// <summary>Returns the setting as "$Id=Value".</summary>
    public override string ToString() => $"${Id}={Value}";

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Moves the changed state and announces it; nothing is raised when it is already this.</summary>
    private void SetChanged(bool value)
    {
        if (_isDirty == value)
            return;

        _isDirty = value;
        OnPropertyChanged(nameof(IsDirty));
    }

    private void OnPropertyChanged(string name) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
