/*
 * GrblSettingParser.cs - part of ioSender Core library
 *
 * Parses a Grbl $ES settings-metadata line into a protocol-neutral ControllerSetting. The $ES
 * pipe format is Grbl's own, so it lives here rather than on the neutral type.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Reads Grbl's <c>$ES</c> setting-detail lines into <see cref="ControllerSetting"/> objects.
/// Format: Id|GroupId|Name|Unit|DataType|Format|Min|Max|[RebootRequired]|[AllowNull]
/// </summary>
public static class GrblSettingParser
{
    /// <summary>Parse one <c>$ES</c> line. Malformed fields are read leniently.</summary>
    /// <remarks>
    /// Real grblHAL wraps each line as <c>[SETTING:id|groupId|name|unit|...]</c>, while the
    /// simulator and some legacy dumps omit the bracket wrapper. Both forms are accepted.
    /// </remarks>
    public static ControllerSetting ParseEsLine(string data)
    {
        string body = data.Trim();
        if (body.StartsWith("[SETTING:", StringComparison.OrdinalIgnoreCase) && body.EndsWith(']'))
            body = body.Substring("[SETTING:".Length, body.Length - "[SETTING:".Length - 1);

        string[] values = body.Split('|');

        // $ES contents come from the controller: a malformed field must not abort
        // the whole settings load, so every numeric field is parsed leniently.
        var setting = new ControllerSetting
        {
            Id = int.TryParse(values[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) ? id : 0,
            GroupId = values.Length > 1 &&
                      int.TryParse(values[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int groupId)
                ? groupId
                : 0,
            Name = values.Length > 2 ? values[2] : string.Empty,
            Unit = values.Length > 3 ? values[3] : string.Empty,
            DataType = values.Length > 4 && values[4].Length > 0 &&
                       int.TryParse(values[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dataType)
                ? (ControllerSettingDataType)dataType
                : ControllerSettingDataType.TEXT,
            Format = values.Length > 5 ? values[5] : string.Empty,
            Min = values.Length > 6 && values[6].Length > 0 &&
                  double.TryParse(values[6], NumberStyles.Float, CultureInfo.InvariantCulture, out double min)
                ? min
                : double.NaN,
            Max = values.Length > 7 && values[7].Length > 0 &&
                  double.TryParse(values[7], NumberStyles.Float, CultureInfo.InvariantCulture, out double max)
                ? max
                : double.NaN,
            RebootRequired = values.Length > 8 && values[8] == "1",
            AllowNull = values.Length > 9 && values[9] == "1"
        };

        setting.EnglishName = setting.Name;
        return setting;
    }
}
