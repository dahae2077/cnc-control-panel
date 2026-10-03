/*
 * GrblSettingSerializer.cs - part of ioSender Core library
 *
 * Export / Import of Grbl settings to/from the format used by $$ and $+ commands.
 *
 * v0.01 / 2026-06-19 / Io Engineering (Terje Io)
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
using System.Text.RegularExpressions;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Serializes and deserializes Grbl settings in the standard "$N=V" format.
/// Supports the header comments produced by the original CNC Core Export().
/// </summary>
public static class GrblSettingSerializer
{
    private static readonly Regex SettingLineRegex = new(
        @"^\$(\d+)\s*=\s*(.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex CommentSettingRegex = new(
        @"^;\s*(\d+)\s*-\s*(.+)$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Export a collection of GrblSettingDetail to the standard text format.
    /// Format: each setting is "$Id=Value", optionally preceded by "; Id - Name".
    /// </summary>
    public static string Export(IEnumerable<GrblSettingDetail> settings)
    {
        var lines = new List<string>();

        // Header
        lines.Add(";");
        lines.Add("; " + DateTime.Now.ToString("yyyy-MM-ddTHH:mm"));
        lines.Add(";");

        foreach (var setting in settings)
        {
            if (!string.IsNullOrEmpty(setting.Name))
                lines.Add($"; {setting.Id} - {setting.Name}");

            lines.Add(setting.ToString());
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Export with firmware metadata header (matching original CNC Core format).
    /// </summary>
    public static string Export(IEnumerable<GrblSettingDetail> settings, GrblFirmwareInfo? firmwareInfo)
    {
        var lines = new List<string>();

        if (firmwareInfo != null)
        {
            if (firmwareInfo.IsGrblHAL)
                lines.Add("%");

            lines.Add(";");
            lines.Add("; " + DateTime.Now.ToString("yyyy-MM-ddTHH:mm"));
            lines.Add(";");
            lines.Add("; " + firmwareInfo.Firmware +
                      (firmwareInfo.Identity.Length > 0 ? ":" + firmwareInfo.Identity : ""));
            lines.Add("; " + firmwareInfo.Version);
            lines.Add("; [OPT:" + firmwareInfo.Options + "]");

            if (firmwareInfo.NewOptions.Length > 0)
                lines.Add("; [NEWOPT:" + firmwareInfo.NewOptions + "]");

            foreach (string opt in firmwareInfo.SystemInfo)
                lines.Add("; " + opt);

            lines.Add(";");

            if (firmwareInfo.Identity.Length > 0)
                lines.Add($"{GrblConstants.CMD_GETINFO}={firmwareInfo.Identity}");
        }
        else
        {
            lines.Add(";");
            lines.Add("; " + DateTime.Now.ToString("yyyy-MM-ddTHH:mm"));
            lines.Add(";");
        }

        foreach (var setting in settings)
        {
            if (!string.IsNullOrEmpty(setting.Name))
                lines.Add($"; {setting.Id} - {setting.Name}");

            lines.Add(setting.ToString());
        }

        if (firmwareInfo?.IsGrblHAL == true)
            lines.Add("%");

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// Import settings from a text block in "$N=V" format.
    /// Lines starting with ';' are treated as comments and skipped
    /// (but "; N - Name" lines are used to annotate the following setting).
    /// </summary>
    public static List<GrblSettingDetail> Import(string data)
    {
        var settings = new List<GrblSettingDetail>();
        string? pendingComment = null;

        if (string.IsNullOrWhiteSpace(data))
            return settings;

        foreach (string rawLine in data.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string line = rawLine.Trim();

            if (line.Length == 0 || line == "%")
                continue;

            // Comment line – could be "; Id - Name"
            if (line.StartsWith(';'))
            {
                var match = CommentSettingRegex.Match(line);
                if (match.Success)
                {
                    pendingComment = match.Groups[2].Value.Trim();
                }
                continue;
            }

            // Setting line: $Id=Value
            var settingMatch = SettingLineRegex.Match(line);
            if (settingMatch.Success)
            {
                if (int.TryParse(settingMatch.Groups[1].Value, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out int id))
                {
                    string value = settingMatch.Groups[2].Value.Trim();
                    var detail = new GrblSettingDetail(id, value);

                    if (pendingComment != null)
                    {
                        detail.Name = pendingComment;
                        detail.EnglishName = pendingComment;
                        pendingComment = null;
                    }

                    settings.Add(detail);
                }
            }
            else
            {
                // Non-setting line (e.g. $I=..., $N0=...)
                // Skip for now; could be parsed by other handlers
                pendingComment = null;
            }
        }

        return settings;
    }
}
