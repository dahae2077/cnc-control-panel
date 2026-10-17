/*
 * GrblStateParser.cs - part of ioSender Core library
 *
 * Ported from CNC Core GrblViewModel.cs (ParseStatus, Set, etc.).
 * WPF/ViewModel dependencies removed; pure parsing logic.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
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
            if (Enum.TryParse(pair[0], true, out ControllerStatus state))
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

    /// <summary>
    /// Fold one <c>key:value</c> element of a status report into <paramref name="report"/>.
    ///
    /// A report carries a field only when something changed it, so a key that is absent keeps the
    /// report's default. <c>D</c> (lathe radius/diameter mode) and <c>S</c> (spindle number) are
    /// reported by the controller but nothing in the report models them, so they fall through.
    /// </summary>
    private static void ParseField(string key, string value, GrblStateReport report)
    {
        switch (key)
        {
            case "MPos":
            case "WPos":
            case "WCO":
                ParsePositionField(key, value, report);
                break;

            case "A": ParseAccessoryState(value, report); break;
            case "WCS": report.WorkCoordinateSystem = value; break;
            case "Bf": ParseBufferAvailability(value, report); break;
            case "Ln": report.LineNumber = ParseInt(value); break;

            case "FS":
            case "F":
            case "Ov":
                ParseRateField(key, value, report);
                break;

            case "PWM":
            case "P":
                ParseSpindleField(key, value, report);
                break;

            case "Pn":
            case "Sc":
            case "Fan":
            case "In":
                ParseSignalField(key, value, report);
                break;

            case "T": ParseToolField(value, report); break;
            case "TLR": report.IsTloReferenceSet = value != "0"; break;
            case "MPG": report.IsMPGActive = value == "1"; break;
            case "H": ParseHomedState(value, report); break;
            case "$C": report.SysCommandsAlwaysAvailable = value != "0"; break;
            case "AR": ParseAutoReport(value, report); break;
            case "THC": ParseThc(value, report); break;
            case "Enc": ParseEncoderMode(value, report); break;
            case "FW": report.Firmware = value; break;
        }
    }

    // ── Positions ───────────────────────────────────────────────

    /// <summary>MPos, WPos and WCO — a position and the frame it is written in.</summary>
    private static void ParsePositionField(string key, string value, GrblStateReport report)
    {
        switch (key)
        {
            case "MPos":
                report.IsMachinePosition = true;
                report.MachinePosition = ParsePosition(value);
                break;

            case "WPos":
                report.IsMachinePosition = false;
                report.WorkPosition = ParsePosition(value);
                break;

            case "WCO":
                report.HasWorkCoordinateOffset = true;
                report.WorkCoordinateOffset = ParsePosition(value);
                break;
        }
    }

    /// <summary>
    /// H:x,y — x is a bitmask of the homed axes (X = 1, Y = 2, Z = 4, …), y the axes still homing
    /// (agent/specs/grblhal-protocol.md). Reading x as a single flag made a machine that homed X, Y
    /// and Z report "H:7" and be recorded as Unknown.
    /// </summary>
    private static void ParseHomedState(string value, GrblStateReport report)
    {
        var hs = value.Split(',');

        report.HomedAxes = hs.Length > 0 && int.TryParse(hs[0], NumberStyles.Integer,
                                                         CultureInfo.InvariantCulture, out int homedAxes)
            ? homedAxes
            : 0;

        report.HomedState = report.HomedAxes != 0
            ? HomedState.Homed
            : (report.State == ControllerStatus.Alarm && report.Substate == 11
                ? HomedState.NotHomed
                : HomedState.Unknown);
    }

    // ── Machine state ───────────────────────────────────────────

    /// <summary>A — the accessory state letters (mist, flood, tool change, spindle direction).</summary>
    private static void ParseAccessoryState(string value, GrblStateReport report)
    {
        report.AccessoryState = value;

        if (string.IsNullOrEmpty(value))
        {
            report.Mist = report.Flood = report.IsToolChanging = false;
            report.SpindleState = ' ';
            return;
        }

        report.Mist = value.Contains('M');
        report.Flood = value.Contains('F');
        report.IsToolChanging = value.Contains('T');
        report.SpindleState = value.Contains('S') ? 'S' : (value.Contains('C') ? 'C' : ' ');
    }

    /// <summary>Bf — how much room is left in the planner and receive buffers.</summary>
    private static void ParseBufferAvailability(string value, GrblStateReport report)
    {
        string[] buffers = value.Split(',');

        report.PlanBufferAvailable = buffers.Length > 0
            ? ParseInt(buffers[0])
            : 0;

        report.RxBufferAvailable = buffers.Length > 1
            ? ParseInt(buffers[1])
            : 0;
    }

    /// <summary>T — the selected tool. T0 unloads the tool.</summary>
    /// <remarks>
    /// The code is grblHAL's — a tool can be named, not only numbered — and both spellings reach
    /// the neutral report: the number is what #5400 counts with, the code is what
    /// #&lt;_selected_tool&gt; names.
    /// </remarks>
    private static void ParseToolField(string value, GrblStateReport report)
    {
        report.ToolNumber = value == "0" ? 0 : ParseInt(value);
        report.ToolCode = value == "0" ? string.Empty : value;
    }

    private static void ParseAutoReport(string value, GrblStateReport report)
    {
        report.AutoReportingEnabled = true;
        report.AutoReportInterval = ParseInt(value);
    }

    private static void ParseEncoderMode(string value, GrblStateReport report)
    {
        var enc = value.Split(',');

        if (enc.Length > 0 && int.TryParse(enc[0], out int encMode))
            report.OverrideEncoderMode = (GrblEncoderMode)encMode;
    }

    // ── Rates ───────────────────────────────────────────────────

    /// <summary>FS (feed rate and spindle RPM), F (feed rate) and Ov (the three overrides).</summary>
    private static void ParseRateField(string key, string value, GrblStateReport report)
    {
        switch (key)
        {
            case "FS":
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
                break;

            case "F":
                report.FeedRate = string.IsNullOrEmpty(value) ? 0d : ParseDouble(value);
                break;

            case "Ov":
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
                break;
        }
    }

    /// <summary>PWM — the spindle PWM value, and P — the probe index in use.</summary>
    private static void ParseSpindleField(string key, string value, GrblStateReport report)
    {
        switch (key)
        {
            case "PWM":
                report.PWM = ParseInt(value);
                break;

            case "P":
                var state = value.Split(',');
                report.ProbeIndex = state.Length > 0 ? ParseInt(state[0]) : 0;
                break;
        }
    }

    // ── Signals ─────────────────────────────────────────────────

    /// <summary>Pn (input signals), Sc (scaled axes), Fan (fan 0) and In (aux input value).</summary>
    private static void ParseSignalField(string key, string value, GrblStateReport report)
    {
        switch (key)
        {
            case "Pn":
                report.InputSignals = (Signals)BitmaskOf(value, "XYZABCUVWEPRDHSLTOMF");
                break;

            case "Sc":
                report.AxisScaled = (AxisFlags)BitmaskOf(value, GrblConstants.AXISLETTERS);
                report.Scaling = value;
                break;

            case "Fan":
                if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int fanVal))
                    report.Fan0 = (fanVal & 0x1) == 1;
                break;

            case "In":
                report.AuxInputValue = ParseInt(value);
                break;
        }
    }

    /// <summary>THC — torch voltage and the THC status letters.</summary>
    private static void ParseThc(string value, GrblStateReport report)
    {
        var values = value.Split(',');

        if (values.Length > 0)
            report.THCVoltage = ParseDouble(values[0]);

        if (values.Length > 1)
            report.THCSignals = (THCSignals)BitmaskOf(values[1], GrblConstants.THCSIGNALS);
    }

    /// <summary>
    /// Bitmask of the letters a field lists, each letter taking the bit of its position in
    /// <paramref name="letters"/>; letters that are not in it raise nothing.
    /// </summary>
    private static int BitmaskOf(string lettersPresent, string letters)
    {
        int mask = 0;

        foreach (char c in lettersPresent)
        {
            int idx = letters.IndexOf(c);
            if (idx >= 0)
                mask |= (1 << idx);
        }

        return mask;
    }

    /// <summary>
    /// Parse a comma separated axis list into a <see cref="Point6D"/>.
    /// Returns the value instead of taking an out/ref parameter because
    /// <see cref="Point6D"/> is a struct: passing a struct property by value
    /// would mutate a copy and silently leave the report zeroed.
    /// </summary>
    private static Point6D ParsePosition(string values)
    {
        var target = new Point6D();
        double[] pos = ParseDoubleList(values);
        for (int i = 0; i < Math.Min(pos.Length, 9); i++)
            target[i] = pos[i];

        return target;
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
    /// <remarks>
    /// §9 의 <c>$G</c> 응답이 이 형태다. 지금은 상태 보고의 모달 필드를 쓰므로 호출자가 없다.
    /// </remarks>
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

        position = ParsePosition(values[0]);

        if (values.Length >= 2)
            success = values[1] == "1";

        return values.Length >= 2;
    }

    #region Numeric helpers

    /// <summary>Integer value of a field, or 0 when it does not read as one.</summary>
    private static int ParseInt(string value) =>
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : 0;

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
