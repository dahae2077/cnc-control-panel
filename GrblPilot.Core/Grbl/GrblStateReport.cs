/*
 * GrblStateReport.cs - part of ioSender Core library
 *
 * A parsed Grbl real-time status report. The portable facts live in the base
 * (GrblPilot.Core.Protocol.ControllerState); this type adds what only Grbl reports.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Parsed state from a Grbl real-time status report.
/// Example input: &lt;Idle|MPos:0.000,0.000,0.000|Bf:15,128|FS:0,0|WCO:0.000,0.000,0.000&gt;
/// </summary>
/// <remarks>
/// Everything the app reacts to is on <see cref="ControllerState"/>. The fields here are the
/// grblHAL extensions a custom controller protocol has no equivalent for, so they stay out of the
/// neutral contract and only a Grbl-aware consumer reads them.
/// </remarks>
public class GrblStateReport : ControllerState
{
    public int ToolIndex { get; set; } = 0;
    public int ProbeIndex { get; set; } = 0;
    public int PWM { get; set; } = 0;

    public string Tool { get; set; } = string.Empty;
    public bool IsTloReferenceSet { get; set; }
    public bool IsMPGActive { get; set; }

    public string Firmware { get; set; } = string.Empty;

    public AxisFlags AxisScaled { get; set; } = AxisFlags.None;
    public string Scaling { get; set; } = string.Empty;

    public bool Fan0 { get; set; }

    public bool SysCommandsAlwaysAvailable { get; set; }

    public double THCVoltage { get; set; } = double.NaN;
    public THCSignals THCSignals { get; set; } = THCSignals.Off;

    public GrblEncoderMode OverrideEncoderMode { get; set; } = GrblEncoderMode.Unknown;

    public int AuxInputValue { get; set; } = 0;
}
