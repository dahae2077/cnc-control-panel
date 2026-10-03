/*
 * GrblSettingDetail.cs - part of ioSender Core library
 *
 * Ported from CNC Core Grbl.cs GrblSettingDetails class.
 * WPF/ViewModel dependencies removed; plain data model.
 *
 * v0.02 / 2026-06-19 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2019-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Globalization;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Represents a single Grbl setting with its metadata.
/// Constructed from $ES pipe-delimited response lines.
/// Format: Id|GroupId|Name|Unit|DataType|Format|Min|Max|[RebootRequired]|[AllowNull]
/// </summary>
public class GrblSettingDetail
{
    /// <summary>
    /// Parse a pipe-delimited setting detail line from $ES.
    /// </summary>
    public static GrblSettingDetail FromEsLine(string data)
    {
        return new GrblSettingDetail(data);
    }

    private string _value = string.Empty;

    /// <summary>
    /// Construct from $ES response line: Id|GroupId|Name|Unit|DataType|Format|Min|Max|...
    /// </summary>
    public GrblSettingDetail(string data)
    {
        string[] values = data.Split('|');

        // $ES contents come from the controller: a malformed field must not abort
        // the whole settings load, so every numeric field is parsed leniently.
        Id = int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) ? id : 0;
        GroupId = values.Length > 1 &&
                  int.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int groupId)
            ? groupId
            : 0;
        Name = values.Length > 2 ? values[2] : string.Empty;
        EnglishName = Name;
        Unit = values.Length > 3 ? values[3] : string.Empty;
        DataType = values.Length > 4 && values[4].Length > 0 &&
                   int.TryParse(values[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dataType)
            ? (GrblSettingDataType)dataType
            : GrblSettingDataType.TEXT;
        Format = values.Length > 5 ? values[5] : string.Empty;
        Min = values.Length > 6 && values[6].Length > 0 &&
              double.TryParse(values[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double min)
            ? min
            : double.NaN;
        Max = values.Length > 7 && values[7].Length > 0 &&
              double.TryParse(values[7], NumberStyles.Float, CultureInfo.InvariantCulture, out double max)
            ? max
            : double.NaN;
        RebootRequired = values.Length > 8 && values[8] == "1";
        AllowNull = values.Length > 9 && values[9] == "1";
    }

    /// <summary>
    /// Minimal constructor for $$ response lines (setting number only).
    /// </summary>
    public GrblSettingDetail(int id, string value)
    {
        Id = id;
        _value = value;
        Name = string.Empty;
        EnglishName = string.Empty;
        Unit = string.Empty;
        DataType = GrblSettingDataType.FLOAT;
        Format = string.Empty;
        Min = double.NaN;
        Max = double.NaN;
    }

    public int Id { get; set; }
    public int GroupId { get; set; }
    public string GroupName { get; set; } = string.Empty;
    public string Name { get; set; }
    public string EnglishName { get; set; }

    public string Value
    {
        get => _value;
        set
        {
            if (DataType == GrblSettingDataType.FLOAT && !string.IsNullOrEmpty(Format))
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
    public GrblSettingDataType DataType { get; set; }
    public double Min { get; set; }
    public double Max { get; set; }
    public double MinValue => Min;
    public double MaxValue => Max;
    public double DefaultValue => double.NaN;
    public bool AllowNull { get; set; }
    public bool RebootRequired { get; set; }
    public string Description { get; set; } = string.Empty;
    public bool IsDirty { get; set; } = false;

    /// <summary>
    /// Returns the setting as "$Id=Value".
    /// </summary>
    public override string ToString()
    {
        return $"${Id}={Value}";
    }
}

/// <summary>
/// Data type of a Grbl setting, matching grblHAL's $ES enumeration.
/// </summary>
public enum GrblSettingDataType
{
    BOOL = 0,
    BITFIELD,
    XBITFIELD,
    RADIOBUTTONS,
    AXISMASK,
    INTEGER,
    FLOAT,
    TEXT,
    PASSWORD,
    IP4
}
