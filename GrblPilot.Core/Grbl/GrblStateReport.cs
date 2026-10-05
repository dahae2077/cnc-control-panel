/*
 * GrblStateReport.cs - part of ioSender Core library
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
using GrblPilot.Core.GCode;

namespace GrblPilot.Core.Grbl;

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
                    // Work = Machine - WCO. Grbl defines WCO as MPos - WPos (its wiki: "the difference
                    // between machine position and work position"), so subtracting it is what recovers
                    // the work position. The controller sends the work origin as a positive offset.
                    var result = new Point6D();
                    result.Set(MachinePosition);
                    result.Subtract(WorkCoordinateOffset, AxisFlags.All);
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
