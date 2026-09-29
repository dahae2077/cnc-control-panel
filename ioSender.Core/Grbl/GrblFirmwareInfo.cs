/*
 * GrblFirmwareInfo.cs - part of ioSender Core library
 *
 * Ported from CNC Core Grbl.cs GrblInfo static class.
 * Converted to instance class; WPF/ViewModel dependencies removed.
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
using ioSender.Core.GCode;

namespace ioSender.Core.Grbl;

/// <summary>
/// Holds parsed firmware identity information from $I / $I+ responses.
/// Instance-based replacement for the original static GrblInfo class.
/// </summary>
public class GrblFirmwareInfo
{
    #region Properties

    public string Version { get; private set; } = string.Empty;
    public int Build { get; private set; } = 0;
    public bool IsGrblHAL { get; set; }
    public string Firmware { get; set; } = "Grbl";
    public bool ExtendedProtocol { get; set; }
    public string Identity { get; private set; } = string.Empty;
    public string Options { get; private set; } = string.Empty;
    public string NewOptions { get; private set; } = string.Empty;
    public string TrinamicDrivers { get; private set; } = string.Empty;
    public int SerialBufferSize { get; private set; } = 128;
    public int PlanBufferSize { get; private set; } = 16;
    public bool ReportProbeResult { get; set; } = false;
    public bool ForceSetOrigin { get; private set; } = false;
    public bool ExpressionsSupported { get; private set; } = false;
    public int NumTools { get; private set; } = 0;
    public int NumFans { get; private set; } = 0;
    public bool HasATC { get; private set; }
    public bool HasEnums { get; private set; }
    public bool HasSettingDescriptions { get; private set; }
    public bool HasSimpleProbeProtect { get; set; }
    public bool ManualToolChange { get; private set; }
    public bool UseLinenumbers { get; set; }
    public bool HasFS { get; private set; }
    public bool HasSDCard { get; private set; }
    public string UploadProtocol { get; private set; } = string.Empty;
    public string IpAddress { get; private set; } = string.Empty;
    public bool HasPIDLog { get; private set; }
    public bool HasProbe => Probes.Count != 0;
    public bool HasRTC { get; private set; } = false;
    public bool HasVariableSpindle { get; private set; } = false;
    public bool HasReversableSpindle { get; private set; } = true;
    public bool HomingEnabled { get; set; } = false;
    public AxisFlags HomingDirection { get; set; } = AxisFlags.None;
    public bool UseLegacyRTCommands { get; set; } = true;
    public bool MPGMode { get; set; }
    public bool HasFirmwareJog { get; set; } = false;
    public bool LightBurnCluster { get; private set; } = false;
    public bool THCMode { get; set; } = false;
    public bool IsLoaded { get; set; }

    // Position / axis related
    private int _numAxes;
    private string _axisLetters = GrblConstants.AXISLETTERS;

    public int NumAxes
    {
        get => _numAxes;
        private set
        {
            _numAxes = value;
            int flags = 0;
            PositionFormatString = string.Empty;
            for (int i = 0; i < _numAxes; i++)
            {
                flags = (flags << 1) | 0x01;
                PositionFormatString += AxisIndexToLetter(i) + ": {" + i + "}  ";
            }
            PositionFormatString = PositionFormatString.TrimEnd(' ');
            AxisFlags = (AxisFlags)flags;
        }
    }

    public string AxisLetters
    {
        get => _axisLetters;
        private set => _axisLetters = value;
    }

    public string SignalLetters { get; private set; } = "XYZABCUVWEPRDHSLTOMF";

    public string PositionFormatString { get; private set; } = string.Empty;

    public Point6D TravelResolution { get; private set; } = new Point6D();
    public Point6D MaxTravel { get; private set; } = new Point6D();

    public Signals OptionalSignals { get; private set; } = Signals.Off;

    public AxisFlags AxisFlags { get; private set; } = AxisFlags.None;

    public List<string> SystemInfo { get; private set; } = new List<string>();

    #endregion

    #region Static axis utility methods

    /// <summary>
    /// Convert an axis index to its letter using the instance's AxisLetters.
    /// Static overload uses the default GrblConstants.AXISLETTERS.
    /// </summary>
    public static string AxisIndexToLetter(int index, string? axisLetters = null)
    {
        return (axisLetters ?? GrblConstants.AXISLETTERS).Substring(index, 1);
    }

    /// <summary>
    /// Instance helper: axis index → letter for this firmware's axis set.
    /// </summary>
    public string AxisIndexToLetter(int index)
    {
        return AxisLetters.Substring(index, 1);
    }

    public static int AxisLetterToIndex(string letter, string? axisLetters = null)
    {
        return (axisLetters ?? GrblConstants.AXISLETTERS).IndexOf(letter, StringComparison.Ordinal);
    }

    public static int AxisLetterToIndex(char letter, string? axisLetters = null)
    {
        return (axisLetters ?? GrblConstants.AXISLETTERS).IndexOf(letter);
    }

    public int AxisLetterToIndex(string letter)
    {
        return AxisLetters.IndexOf(letter, StringComparison.Ordinal);
    }

    public int AxisLetterToIndex(char letter)
    {
        return AxisLetters.IndexOf(letter);
    }

    public static AxisFlags AxisIndexToFlag(int index)
    {
        return (AxisFlags)(1 << index);
    }

    public static AxisFlags AxisLetterToFlag(string letter, string? axisLetters = null)
    {
        return (AxisFlags)(1 << (axisLetters ?? GrblConstants.AXISLETTERS).IndexOf(letter, StringComparison.Ordinal));
    }

    public static AxisFlags AxisLetterToFlag(char letter, string? axisLetters = null)
    {
        return (AxisFlags)(1 << (axisLetters ?? GrblConstants.AXISLETTERS).IndexOf(letter));
    }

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
                    if (int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int nAxes))
                        NumAxes = nAxes;
                    AxisLetters = parts[2];
                    SignalLetters = AxisLetters + SignalLetters.Substring(9);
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
            // Try to extract version from identity string
            // Typically: "Grbl 1.1f ['$' for help]"
            // or "grblHAL 20230401"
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

        if (s.Length > 1)
            PlanBufferSize = int.Parse(s[1], CultureInfo.InvariantCulture);
        if (s.Length > 2)
            SerialBufferSize = int.Parse(s[2], CultureInfo.InvariantCulture);
        if (s.Length > 3 && IsGrblHAL)
        {
            int nAxes = int.Parse(s[3], CultureInfo.InvariantCulture);
            if (NumAxes != nAxes)
                NumAxes = nAxes;
        }
        if (s.Length > 4)
            NumTools = int.Parse(s[4], CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Parse the NEWOPT field, e.g. "TMC=2209,ENUMS,EXPR,ATC,FS,SD"
    /// </summary>
    public void ParseNewOptions(string newopt)
    {
        NewOptions = newopt;
        string[] items = newopt.Split(',');

        foreach (string value in items)
        {
            if (value.StartsWith("TMC=", StringComparison.Ordinal))
            {
                TrinamicDrivers = value.Substring(4);
            }
            else if (value.StartsWith("ATC=", StringComparison.Ordinal))
            {
                HasATC = true;
            }
            else if (value.StartsWith("PROBES=", StringComparison.Ordinal))
            {
                UpdateProbes((Probes)int.Parse(value.Substring(7), CultureInfo.InvariantCulture));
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
                case "FS":
                    HasFS = true;
                    break;
                case "SD":
                    HasSDCard = HasFS = true;
                    break;
                case "SED":
                    HasSettingDescriptions = true;
                    break;
                case "YM":
                    if (string.IsNullOrEmpty(UploadProtocol))
                        UploadProtocol = "YModem";
                    break;
                case "FTP":
                    UploadProtocol = "FTP";
                    break;
                case "PID":
                    HasPIDLog = true;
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

/// <summary>
/// Simple probe descriptor used by GrblFirmwareInfo.
/// </summary>
public class ProbeInfo
{
    public int Id { get; }
    public string Name { get; }

    public ProbeInfo(int id, string name)
    {
        Id = id;
        Name = name;
    }
}
