/*
 * GrblFirmwareInfo.cs - part of ioSender Core library
 *
 * Ported from CNC Core Grbl.cs GrblInfo static class. Instance-based; the portable half of the
 * identity lives on the base (ControllerIdentity), the grblHAL-specific half here.
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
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
using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Parsed Grbl/grblHAL firmware identity from <c>$I</c> / <c>$I+</c> responses, plus everything the
/// handshake says that only Grbl has.
/// </summary>
public class GrblFirmwareInfo : ControllerIdentity
{
    #region grblHAL-specific properties

    // 앱이 지금 읽지 않는 항목도 남긴다 — 프로토콜(agent/specs/grbl-protocol.md)이 정의한 이름 그대로의
    // 표면이고, 각 줄의 각주가 어느 보고에서 오는 값인지 가리킨다(지우면 커버리지가 코드에서 사라진다).

    public bool IsGrblHAL { get; set; }
    public bool ExtendedProtocol { get; set; }              // §9 — `$I+` 확장 보고를 받는 펌웨어인가
    public string Options { get; private set; } = string.Empty;
    public string NewOptions { get; private set; } = string.Empty;
    public bool ReportProbeResult { get; set; } = false;    // §9 — 프로브 결과를 상태 보고에 싣는가
    public bool ForceSetOrigin { get; private set; } = false;
    public bool ExpressionsSupported { get; private set; } = false;
    public int NumTools { get; private set; } = 0;
    private int NumFans { get; set; } = 0;
    public bool HasATC { get; private set; }
    public bool HasEnums { get; private set; }
    private bool HasSettingDescriptions { get; set; }
    public bool HasSimpleProbeProtect { get; set; }         // §9.1 — 단순 프로브 보호(G38.x) 지원
    private bool ManualToolChange { get; set; }
    public bool UseLinenumbers { get => SupportsLineNumbers; set => SupportsLineNumbers = value; } // §2 — 줄 번호를 붙여 보내는 프로토콜 모드
    private string IpAddress { get; set; } = string.Empty;
    public bool HasProbe => Probes.Count != 0;
    private bool HasRTC { get; set; } = false;
    private bool HomingEnabled { get; set; } = false;
    public AxisFlags HomingDirection { get; set; } = AxisFlags.None;   // §9 — `$H` 가 향하는 축
    private bool UseLegacyRTCommands { get; set; } = true;
    public bool MPGMode { get; set; }                       // §4.1 — `0x8B` MPG 모드 토글
    public bool HasFirmwareJog { get; set; } = false;       // §7.4 — 조그를 펌웨어가 처리하는가(`$J=`)
    private bool LightBurnCluster { get; set; } = false;
    private bool THCMode { get; set; } = false;

    // Position / axis related
    private int _numAxes;

    /// <summary>
    /// How many axes the controller drives. Zero means "not answered yet" — the setter also rebuilds
    /// <see cref="PositionFormatString"/> and the axis flags from the reported letters.
    /// </summary>
    public override int NumAxes
    {
        get => _numAxes;
        set
        {
            _numAxes = value;
            int flags = 0;
            PositionFormatString = string.Empty;
            for (int i = 0; i < value; i++)
            {
                flags = (flags << 1) | 0x01;
                PositionFormatString += GrblAxisUtils.AxisIndexToLetter(i, AxisLetters) + ": {" + i + "}  ";
            }
            PositionFormatString = PositionFormatString.TrimEnd(' ');
            AxisFlags = (AxisFlags)flags;
        }
    }

    private string SignalLetters { get; set; } = "XYZABCUVWEPRDHSLTOMF";

    public string PositionFormatString { get; private set; } = string.Empty;

    public Point6D TravelResolution { get; private set; } = new Point6D();
    public Point6D MaxTravel { get; private set; } = new Point6D();

    public Signals OptionalSignals { get; private set; } = Signals.Off;

    public AxisFlags AxisFlags { get; private set; } = AxisFlags.None;

    #endregion

    #region Parsing

    /// <summary>
    /// Parse a single line from a $I or $I+ response.
    /// Call this for each [XXX:...] line received.
    /// Returns true if the line was recognized and processed.
    /// </summary>
    public bool ParseInfoLine(string data)
    {
        if (!data.StartsWith('['))
            return false;

        string inner = data.Substring(1).TrimEnd(']');
        int colonIdx = inner.IndexOf(':');
        if (colonIdx < 0)
            return false;

        string key = inner.Substring(0, colonIdx);
        string value = inner.Substring(colonIdx + 1);

        switch (key)
        {
            case "VER":
                Version = value;
                if (Version.LastIndexOf('.') > 0)
                {
                    int.TryParse(Version.Substring(Version.LastIndexOf('.') + 1), out int build);
                    Build = build;
                }
                return true;

            case "OPT":
                Options = value;
                ParseOptions(value);
                return true;

            case "AXS":
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int numAxes))
                    NumAxes = numAxes;
                // AXS may carry axis letters in a second part via ParseInfoExtended
                return true;

            case "NEWOPT":
                NewOptions = value;
                ParseNewOptions(value);
                return true;

            case "FIRMWARE":
                Firmware = value;
                SystemInfo.Add(data);
                return true;

            case "SIGNALS":
                {
                    int signals = 0;
                    foreach (char c in value)
                    {
                        int i = SignalLetters.IndexOf(c);
                        if (i >= 0)
                            signals |= (1 << i);
                    }
                    OptionalSignals = (Signals)signals;
                }
                return true;

            case "CLUSTER":
                LightBurnCluster = true;
                SystemInfo.Add(data);
                return true;

            default:
                // Handle auxiliary info lines
                SystemInfo.Add(data);
                if (data.StartsWith("[FANS:", StringComparison.Ordinal))
                {
                    if (int.TryParse(data.Substring(6).TrimEnd(']'), out int fans))
                        NumFans = fans;
                }
                else if (data.StartsWith("[IP:", StringComparison.Ordinal) ||
                         data.StartsWith("[STA IP:", StringComparison.Ordinal) ||
                         data.StartsWith("[AP IP:", StringComparison.Ordinal))
                {
                    IpAddress = data.Substring(data.IndexOf(':') + 1).TrimEnd(']');
                }
                return true;
        }
    }

    /// <summary>
    /// Parse a $I+ extended response which includes axis mapping.
    /// Example: [AXS:3:XYZ]
    /// </summary>
    public void ParseInfoExtended(string data)
    {
        if (!data.StartsWith('['))
            return;

        string inner = data.Substring(1).TrimEnd(']');
        string[] parts = inner.Split(':');

        if (parts.Length >= 2)
        {
            switch (parts[0])
            {
                case "AXS" when parts.Length >= 3:
                    // AxisLetters must be set before NumAxes: the NumAxes setter builds
                    // PositionFormatString from the axis letters, so assigning it afterwards
                    // left the format string describing the previous (default) axis set.
                    AxisLetters = parts[2];
                    SignalLetters = AxisLetters + SignalLetters.Substring(9);
                    if (int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int nAxes))
                        NumAxes = nAxes;
                    break;

                case "VER" when parts.Length >= 3:
                    Version = parts[1];
                    Identity = parts[2];
                    if (Version.LastIndexOf('.') > 0)
                    {
                        int.TryParse(Version.Substring(Version.LastIndexOf('.') + 1), out int build);
                        Build = build;
                    }
                    break;

                default:
                    ParseInfoLine(data);
                    break;
            }
        }
        else
        {
            ParseInfoLine(data);
        }
    }

    /// <summary>
    /// Parse the legacy $I response (single line with version and options).
    /// Example: [$I:grbl 1.1f ['$' for help]]
    /// </summary>
    public void ParseIdentity(string response)
    {
        if (string.IsNullOrEmpty(response))
            return;

        // Handle [$I:...] single-line format
        if (response.StartsWith("[$I:", StringComparison.Ordinal))
        {
            Identity = response.Substring(4, response.Length - 5);
            // Typically: "Grbl 1.1f ['$' for help]" or "grblHAL 20230401"
            var parts = Identity.Split(' ');
            if (parts.Length >= 2)
            {
                Version = parts[1];
                if (Version.LastIndexOf('.') > 0)
                {
                    int.TryParse(Version.Substring(Version.LastIndexOf('.') + 1), out int build);
                    Build = build;
                }
            }
            Firmware = parts[0].Contains("grblHAL", StringComparison.OrdinalIgnoreCase) ? "grblHAL" : "Grbl";
            IsGrblHAL = Firmware == "grblHAL";
        }
        else if (response.StartsWith("[$I+:", StringComparison.Ordinal))
        {
            Identity = response.Substring(5, response.Length - 6);
            var parts = Identity.Split(':');
            if (parts.Length >= 2)
            {
                Version = parts[0];
                if (Version.LastIndexOf('.') > 0)
                {
                    int.TryParse(Version.Substring(Version.LastIndexOf('.') + 1), out int build);
                    Build = build;
                }
                Identity = parts[1];
            }
            Firmware = Identity.Contains("grblHAL", StringComparison.OrdinalIgnoreCase) ? "grblHAL" : "Grbl";
            IsGrblHAL = Firmware == "grblHAL";
        }
        else if (response.StartsWith('['))
        {
            // Generic bracket line
            ParseInfoLine(response);
        }
    }

    /// <summary>
    /// Parse the OPT field, e.g. "VZ,15,128,3,2"
    /// </summary>
    private void ParseOptions(string options)
    {
        string[] s = options.Split(',');
        if (s.Length == 0)
            return;

        if (s[0].Contains('+'))
            OptionalSignals |= Signals.SafetyDoor;
        ForceSetOrigin = s[0].Contains('Z');
        HasVariableSpindle = s[0].Contains('V');
        HasReversableSpindle = !s[0].Contains('D');

        // Controller responses are untrusted input: never let a malformed
        // numeric field abort $I parsing with a FormatException.
        if (s.Length > 1 && int.TryParse(s[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int planBuffer))
            PlanBufferSize = planBuffer;
        if (s.Length > 2 && int.TryParse(s[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int serialBuffer))
            SerialBufferSize = serialBuffer;
        if (s.Length > 3 && IsGrblHAL &&
            int.TryParse(s[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int nAxes))
        {
            if (NumAxes != nAxes)
                NumAxes = nAxes;
        }
        if (s.Length > 4 && int.TryParse(s[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int numTools))
            NumTools = numTools;
    }

    /// <summary>
    /// Parse the NEWOPT field, e.g. "ENUMS,EXPR,ATC"
    /// </summary>
    public void ParseNewOptions(string newopt)
    {
        NewOptions = newopt;
        string[] items = newopt.Split(',');

        foreach (string value in items)
        {
            if (value.StartsWith("ATC=", StringComparison.Ordinal))
            {
                HasATC = true;
            }
            else if (value.StartsWith("PROBES=", StringComparison.Ordinal))
            {
                if (int.TryParse(value.Substring(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out int probes))
                    UpdateProbes((Probes)probes);
            }
            else switch (value)
            {
                case "ENUMS":
                    HasEnums = true;
                    break;
                case "EXPR":
                    ExpressionsSupported = true;
                    break;
                case "TC":
                    ManualToolChange = true;
                    break;
                case "THC":
                    THCMode = true;
                    break;
                case "ATC":
                    HasATC = true;
                    break;
                case "RTC":
                    HasRTC = true;
                    break;
                case "ETH":
                    break;
                case "HOME":
                    HomingEnabled = true;
                    break;
                case "SED":
                    HasSettingDescriptions = true;
                    break;
                case "NOPROBE":
                    Probes.Clear();
                    break;
                case "BD":
                    OptionalSignals |= Signals.BlockDelete;
                    break;
                case "ES":
                    OptionalSignals |= Signals.EStop;
                    break;
                case "MW":
                    OptionalSignals |= Signals.MotorWarning;
                    break;
                case "OS":
                    OptionalSignals |= Signals.OptionalStop;
                    break;
                case "RT+":
                case "RT-":
                    UseLegacyRTCommands = false;
                    break;
            }
        }
    }

    /// <summary>
    /// Detect number of axes from a real-time status report.
    /// </summary>
    /// <remarks>
    /// §5.2 — 축 수는 <c>$I</c> 가 아니라 상태 보고의 <c>MPos</c>/<c>WPos</c> 필드 길이로 알 수 있다.
    /// 지금 앱은 접속 시 한 번만 <see cref="NumAxes"/> 를 세우므로 상시 호출자가 없다.
    /// </remarks>
    public bool DetectNumAxes(string rtReport)
    {
        var segments = rtReport.Split('|');
        if (segments.Length > 1)
        {
            var pos = segments[1].Split(':');
            if ((pos[0] == "MPos" || pos[0] == "WPos") && pos.Length > 1)
            {
                int count = pos[1].Split(',').Length;
                if (NumAxes != count)
                {
                    NumAxes = count;
                    return true;
                }
            }
        }
        return false;
    }

    #endregion

    #region Probes

    public List<ProbeInfo> Probes { get; private set; } = new List<ProbeInfo> { new ProbeInfo(0, "Primary") };

    private void UpdateProbes(Probes probes)
    {
        if (probes.HasFlag(Core.Grbl.Probes.Standard))
        {
            if (!Probes.Any(p => p.Id == 0))
                Probes.Add(new ProbeInfo(0, "Primary"));
        }
        else
        {
            var existing = Probes.FirstOrDefault(p => p.Id == 0);
            if (existing != null)
                Probes.Remove(existing);
        }

        if (probes.HasFlag(Core.Grbl.Probes.Toolsetter) && !Probes.Any(p => p.Id == 1))
            Probes.Add(new ProbeInfo(1, "ToolSetter"));

        if (probes.HasFlag(Core.Grbl.Probes.Probe2) && !Probes.Any(p => p.Id == 2))
            Probes.Add(new ProbeInfo(2, "Secondary"));
    }

    #endregion
}
