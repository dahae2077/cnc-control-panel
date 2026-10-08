/*
 * ControllerSetting.cs - part of ioSender Core library
 *
 * One controller setting with its metadata, in protocol-neutral terms. A protocol builds these
 * from whatever its own settings dump looks like (Grbl's $ES/$$/$EG lines, a custom frame, …).
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;

namespace GrblPilot.Core.Protocol;

/// <summary>
/// A single controller setting: its identifier, its metadata and its current value. What the
/// settings panel displays, edits, exports and writes back.
/// </summary>
public class ControllerSetting
{
    private string _value = string.Empty;

    public ControllerSetting()
    {
        Name = string.Empty;
        EnglishName = string.Empty;
    }

    /// <summary>Minimal setting: an identifier and a value, with no metadata.</summary>
    public ControllerSetting(int id, string value)
    {
        Id = id;
        _value = value;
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
    public string Value
    {
        get => _value;
        set
        {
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
            if (_value != value)
            {
                _value = value;
                IsDirty = true;
            }
        }
    }

    public string Unit { get; set; } = string.Empty;
    public string Format { get; set; } = string.Empty;
    public ControllerSettingDataType DataType { get; set; }
    public double Min { get; set; }
    public double Max { get; set; }
    public double MinValue => Min;
    public double MaxValue => Max;
    public double DefaultValue => double.NaN;
    public bool AllowNull { get; set; }
    public bool RebootRequired { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsDirty { get; set; } = false;

    /// <summary>Returns the setting as "$Id=Value".</summary>
    public override string ToString() => $"${Id}={Value}";
}
