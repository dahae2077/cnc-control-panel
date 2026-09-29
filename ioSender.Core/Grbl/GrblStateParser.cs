/*
 * GrblStateParser.cs - part of ioSender Core library
 *
 * Ported from CNC Core GrblViewModel.cs (ParseStatus, Set, etc.).
 * WPF/ViewModel dependencies removed; pure parsing logic.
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
using ioSender.Core.GCode;

namespace ioSender.Core.Grbl;

/// <summary>
/// Parsed state from a Grbl real-time status report.
/// Example input: &lt;Idle|MPos:0.000,0.000,0.000|Bf:15,128|FS:0,0|WCO:0.000,0.000,0.000&gt;
/// </summary>
public class GrblStateReport
{
    public GrblStates State { get; set; } = GrblStates.Unknown;
    public int Substate { get; set; } = 0;

    /// <summary>Machine position (MPos).</summary>
    public Point6D MachinePosition { get; set; } = new Point6D();

    /// <summary>Work position (WPos).</summary>
    public Point6D WorkPosition { get; set; } = new Point6D();

    /// <summary>Work coordinate offset (WCO).</summary>
    public Point6D WorkCoordinateOffset { get; set; } = new Point6D();

    /// <summary>Is the primary position report machine-based?</summary>
    public bool IsMachinePosition { get; set; } = false;

    /// <summary>Does the report include WCO?</summary>
    public bool HasWorkCoordinateOffset { get; set; } = false;

    public double FeedRate { get; set; } = 0d;
    public double SpindleRPM { get; set; } = 0d;
    public double ActualSpindleRPM { get; set; } = double.NaN;

    public int FeedOverride { get; set; } = 100;
    public int RapidOverride { get; set; } = 100;
    public int SpindleOverride { get; set; } = 100;

    /// <summary>Current input signals (Pn field).</summary>
    public Signals InputSignals { get; set; } = Signals.Off;

    /// <summary>Accessory state: M=Mist, F=Flood, S=Spindle CW, C=Spindle CCW, T=Tool change.</summary>
    public string AccessoryState { get; set; } = string.Empty;

    public bool Mist { get; set; }
    public bool Flood { get; set; }
    public bool IsToolChanging { get; set; }
    public char SpindleState { get; set; } = ' '; // 'S'=CW, 'C'=CCW, ' '=Off

    public int ToolIndex { get; set; } = 0;
    public int ProbeIndex { get; set; } = 0;

    public int PlanBufferAvailable { get; set; } = 0;
    public int RxBufferAvailable { get; set; } = 0;

    public int LineNumber { get; set; } = 0;
    public int PWM { get; set; } = 0;

    public string WorkCoordinateSystem { get; set; } = string.Empty;

    public string Firmware { get; set; } = string.Empty;

    public AxisFlags AxisScaled { get; set; } = AxisFlags.None;
    public string Scaling { get; set; } = string.Empty;

    public bool Fan0 { get; set; }
    public string SDCardStatus { get; set; } = string.Empty;
    public SDState SDCardMountStatus { get; set; } = SDState.Unmounted;

    public string Tool { get; set; } = string.Empty;
    public bool IsTloReferenceSet { get; set; }
    public bool IsMPGActive { get; set; }
    public HomedState HomedState { get; set; } = HomedState.Unknown;

    public bool SysCommandsAlwaysAvailable { get; set; }
    public bool AutoReportingEnabled { get; set; }
    public int AutoReportInterval { get; set; } = 0;

    public double THCVoltage { get; set; } = double.NaN;
    public THCSignals THCSignals { get; set; } = THCSignals.Off;

    public GrblEncoderMode OverrideEncoderMode { get; set; } = GrblEncoderMode.Unknown;

    public int AuxInputValue { get; set; } = 0;

    /// <summary>
    /// Compute the logical work position from the parsed fields.
    /// </summary>
    public Point6D ComputedWorkPosition
    {
        get
        {
            if (IsMachinePosition)
            {
                if (HasWorkCoordinateOffset)
                {
                    // Work = Machine - WCO
                    var result = new Point6D();
                    result.Set(MachinePosition);
                    result.Add(WorkCoordinateOffset, AxisFlags.All);
                    return result;
                }
                return MachinePosition;
            }
            else
            {
                return WorkPosition;
            }
        }
    }
}

/// <summary>
/// Static parser for Grbl real-time status reports, alarm/error codes, GC status, and probe status.
/// </summary>
public static class GrblStateParser
{
    /// <summary>
    /// Parse a Grbl real-time status report line.
    /// Example: "&lt;Idle|MPos:0.000,0.000,0.000|Bf:15,128|FS:0,0|WCO:0.000,0.000,0.000&gt;"
    /// </summary>
    public static GrblStateReport ParseStatus(string data)
    {
        var report = new GrblStateReport();

        if (string.IsNullOrEmpty(data) || !data.StartsWith('<'))
            return report;

        string inner = data.TrimStart('<').TrimEnd('>');
        string[] elements = inner.Split('|');

        if (elements.Length == 0)
            return report;

        // First element: state (e.g., "Idle" or "Run:2")
        {
            string[] pair = elements[0].Split(':');
            if (Enum.TryParse(pair[0], true, out GrblStates state))
                report.State = state;
            if (pair.Length > 1 && int.TryParse(pair[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int substate))
                report.Substate = substate;
        }

        // Remaining elements: key:value pairs
        for (int i = 1; i < elements.Length; i++)
        {
            string[] pair = elements[i].Split(':');
            if (pair.Length != 2)
                continue;

            ParseField(pair[0], pair[1], report);
        }

        return report;
    }

    private static void ParseField(string key, string value, GrblStateReport report)
    {
        switch (key)
        {
            case "MPos":
                report.IsMachinePosition = true;
                ParsePosition(value, report.MachinePosition);
                break;

            case "WPos":
                report.IsMachinePosition = false;
                ParsePosition(value, report.WorkPosition);
                break;

            case "WCO":
                report.HasWorkCoordinateOffset = true;
                ParsePosition(value, report.WorkCoordinateOffset);
                break;

            case "A":
                report.AccessoryState = value;
                if (string.IsNullOrEmpty(value))
                {
                    report.Mist = report.Flood = report.IsToolChanging = false;
                    report.SpindleState = ' ';
                }
                else
                {
                    report.Mist = value.Contains('M');
                    report.Flood = value.Contains('F');
                    report.IsToolChanging = value.Contains('T');
                    report.SpindleState = value.Contains('S') ? 'S' : (value.Contains('C') ? 'C' : ' ');
                }
                break;

            case "WCS":
                report.WorkCoordinateSystem = value;
                break;

            case "Bf":
                {
                    string[] buffers = value.Split(',');
                    int pb = 0, rx = 0;
                    if (buffers.Length > 0)
                        int.TryParse(buffers[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out pb);
                    report.PlanBufferAvailable = pb;
                    if (buffers.Length > 1)
                        int.TryParse(buffers[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out rx);
                    report.RxBufferAvailable = rx;
                }
                break;

            case "Ln":
                int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ln);
                report.LineNumber = ln;
                break;

            case "FS":
                {
                    if (string.IsNullOrEmpty(value))
                    {
                        report.FeedRate = report.SpindleRPM = 0d;
                        report.ActualSpindleRPM = double.NaN;
                    }
                    else
                    {
                        double[] fsValues = ParseDoubleList(value);
                        if (fsValues.Length > 0)
                            report.FeedRate = fsValues[0];
                        if (fsValues.Length > 1)
                            report.SpindleRPM = fsValues[1];
                        if (fsValues.Length > 2)
                            report.ActualSpindleRPM = fsValues[2];
                    }
                }
                break;

            case "F":
                if (string.IsNullOrEmpty(value))
                    report.FeedRate = 0d;
                else
                    report.FeedRate = ParseDouble(value);
                break;

            case "FW":
                report.Firmware = value;
                break;

            case "PWM":
                int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int pwm);
                report.PWM = pwm;
                break;

            case "P":
                {
                    var state = value.Split(',');
                    int probe = 0;
                    if (state.Length > 0)
                        int.TryParse(state[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out probe);
                    report.ProbeIndex = probe;
                }
                break;

            case "Pn":
                {
                    int s = 0;
                    foreach (char c in value)
                    {
                        int idx = "XYZABCUVWEPRDHSLTOMF".IndexOf(c);
                        if (idx >= 0)
                            s |= (1 << idx);
                    }
                    report.InputSignals = (Signals)s;
                }
                break;

            case "Ov":
                {
                    if (string.IsNullOrEmpty(value))
                    {
                        report.FeedOverride = report.RapidOverride = report.SpindleOverride = 100;
                    }
                    else
                    {
                        double[] ovValues = ParseDoubleList(value);
                        if (ovValues.Length > 0)
                            report.FeedOverride = (int)ovValues[0];
                        if (ovValues.Length > 1)
                            report.RapidOverride = (int)ovValues[1];
                        if (ovValues.Length > 2)
                            report.SpindleOverride = (int)ovValues[2];
                    }
                }
                break;

            case "S":
                int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int spindleNum);
                break;

            case "Sc":
                {
                    int s = 0;
                    foreach (char c in value)
                    {
                        int idx = GrblConstants.AXISLETTERS.IndexOf(c);
                        if (idx >= 0)
                            s |= (1 << idx);
                    }
                    report.AxisScaled = (AxisFlags)s;
                    report.Scaling = value;
                }
                break;

            case "Fan":
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fanVal))
                    report.Fan0 = (fanVal & 0x1) == 1;
                break;

            case "SD":
                if (value != "Pending")
                {
                    var opts = value.Split(',');
                    if (opts.Length == 1)
                    {
                        if (Enum.TryParse(opts[0], true, out SDState mntState))
                            report.SDCardMountStatus = mntState;
                    }
                    else
                    {
                        report.SDCardStatus = value;
                    }
                }
                break;

            case "T":
                report.Tool = value == "0" ? GrblConstants.NO_TOOL : value;
                report.ToolIndex = value == "0" ? 0 : (int.TryParse(value, out int t) ? t : 0);
                break;

            case "TLR":
                report.IsTloReferenceSet = value != "0";
                break;

            case "MPG":
                report.IsMPGActive = value == "1";
                break;

            case "H":
                {
                    var hs = value.Split(',');
                    report.HomedState = hs[0] == "1"
                        ? HomedState.Homed
                        : (report.State == GrblStates.Alarm && report.Substate == 11
                            ? HomedState.NotHomed
                            : HomedState.Unknown);
                }
                break;

            case "D":
                // Lathe mode: 0=Radius, 1=Diameter
                break;

            case "$C":
                report.SysCommandsAlwaysAvailable = value != "0";
                break;

            case "AR":
                report.AutoReportingEnabled = true;
                report.AutoReportInterval = string.IsNullOrEmpty(value) ? 0 : int.Parse(value, CultureInfo.InvariantCulture);
                break;

            case "THC":
                {
                    var values = value.Split(',');
                    if (values.Length > 0)
                        report.THCVoltage = ParseDouble(values[0]);

                    if (values.Length > 1)
                    {
                        int s = 0;
                        foreach (char c in values[1])
                        {
                            int idx = GrblConstants.THCSIGNALS.IndexOf(c);
                            if (idx >= 0)
                                s |= (1 << idx);
                        }
                        report.THCSignals = (THCSignals)s;
                    }
                }
                break;

            case "Enc":
                {
                    var enc = value.Split(',');
                    if (enc.Length > 0 && int.TryParse(enc[0], out int encMode))
                        report.OverrideEncoderMode = (GrblEncoderMode)encMode;
                }
                break;

            case "In":
                int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int auxVal);
                report.AuxInputValue = auxVal;
                break;
        }
    }

    /// <summary>
    /// Parse a comma-separated position string into a Point6D.
    /// </summary>
    private static void ParsePosition(string values, Point6D target)
    {
        double[] pos = ParseDoubleList(values);
        for (int i = 0; i < Math.Min(pos.Length, 9); i++)
            target[i] = pos[i];
    }

    /// <summary>
    /// Parse alarm code from "ALARM:N" response.
    /// </summary>
    public static int ParseAlarmCode(string data)
    {
        if (string.IsNullOrEmpty(data) || !data.StartsWith("ALARM", StringComparison.OrdinalIgnoreCase))
            return -1;

        string[] parts = data.Split(':');
        if (parts.Length == 2 && int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
            return code;

        return -1;
    }

    /// <summary>
    /// Parse error code from "error:N" response.
    /// </summary>
    public static int ParseErrorCode(string data)
    {
        if (string.IsNullOrEmpty(data) || !data.StartsWith("error:", StringComparison.OrdinalIgnoreCase))
            return -1;

        string numStr = data.Substring(6).Trim();
        if (int.TryParse(numStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int code))
            return code;

        return -1;
    }

    /// <summary>
    /// Parse [GC:...] parser state response; returns the inner GC state string.
    /// </summary>
    public static string ParseGCStatus(string data)
    {
        if (string.IsNullOrEmpty(data) || !data.StartsWith("[GC:", StringComparison.Ordinal))
            return string.Empty;

        return data.Substring(4).TrimEnd(']');
    }

    /// <summary>
    /// Parse [PRB:...] probe status response; returns the probe position.
    /// Returns true if successful.
    /// </summary>
    public static bool ParseProbeStatus(string data, out Point6D position, out bool success)
    {
        position = new Point6D();
        success = false;

        if (string.IsNullOrEmpty(data) || !data.StartsWith("[PRB:", StringComparison.Ordinal))
            return false;

        string inner = data.Substring(5).TrimEnd(']');
        string[] values = inner.Split(':');

        if (values.Length < 2)
            return false;

        ParsePosition(values[0], position);

        if (values.Length >= 2)
            success = values[1] == "1";

        return values.Length >= 2;
    }

    #region Numeric helpers

    private static double[] ParseDoubleList(string s)
    {
        string[] parts = s.Split(',');
        double[] values = new double[parts.Length];

        for (int i = 0; i < parts.Length; i++)
        {
            if (!double.TryParse(parts[i], NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out values[i]))
                values[i] = 0.0d;
        }

        return values;
    }

    private static double ParseDouble(string value)
    {
        if (string.IsNullOrEmpty(value))
            return double.NaN;

        value = value.Trim();
        if (value.Length == 0)
            return double.NaN;

        if (double.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out double result))
            return result;

        return double.NaN;
    }

    #endregion
}
