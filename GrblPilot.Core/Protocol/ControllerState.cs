/*
 * ControllerState.cs - part of ioSender Core library
 *
 * The status a controller reports, in protocol-neutral terms. A protocol parses its own status
 * line into this (Grbl's parser produces a GrblStateReport, which derives from it).
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.Protocol;

/// <summary>
/// One status report, as the app understands it: where the machine is, what it is doing and what is
/// switched on. Only the facts every controller protocol has are here — protocol extras live in a
/// derived type (Grbl reports THC voltage and scaling, for instance).
/// </summary>
public class ControllerState
{
    public ControllerStatus State { get; set; } = ControllerStatus.Unknown;

    /// <summary>Sub-state a report may carry (Grbl's <c>Run:2</c>); 0 when there is none.</summary>
    public int Substate { get; set; }

    /// <summary>Machine position (MPos).</summary>
    public Point6D MachinePosition { get; set; } = new Point6D();

    /// <summary>Work position (WPos), when the controller reports it directly.</summary>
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

    /// <summary>Current input signals (limit switches, probe, E-stop, …).</summary>
    public Signals InputSignals { get; set; } = Signals.Off;

    /// <summary>Raw accessory field the controller reported, kept for the trace.</summary>
    public string AccessoryState { get; set; } = string.Empty;

    public bool Mist { get; set; }
    public bool Flood { get; set; }
    public bool IsToolChanging { get; set; }

    /// <summary>
    /// Tool the controller reports as loaded — its <c>T:</c> field, where <c>0</c> means none
    /// (<c>T0</c> unloads). Read by <c>#5400</c> and <c>#&lt;_current_tool&gt;</c>.
    /// </summary>
    public int ToolNumber { get; set; }

    /// <summary>
    /// The code the controller reported the loaded tool under — a number for most, a name
    /// (<c>probe</c>) where the controller lets tools be named. Empty when none is loaded. Read by
    /// <c>#&lt;_selected_tool&gt;</c> through <c>IMachine.SelectedTool</c>, which answers -1 for a
    /// code that is not a number rather than faulting the expression around it.
    /// </summary>
    public string ToolCode { get; set; } = string.Empty;

    /// <summary>'S' = CW, 'C' = CCW, ' ' = off.</summary>
    public char SpindleState { get; set; } = ' ';

    public int PlanBufferAvailable { get; set; } = 0;
    public int RxBufferAvailable { get; set; } = 0;

    public int LineNumber { get; set; } = 0;

    /// <summary>Active work coordinate system, as a code ("G54"); empty when unreported.</summary>
    public string WorkCoordinateSystem { get; set; } = string.Empty;

    public HomedState HomedState { get; set; } = HomedState.Unknown;

    /// <summary>
    /// Which axes the controller reports as homed, as a bitmask (X = 1, Y = 2, Z = 4, A = 8, …).
    /// Zero when nothing is homed or the report carried no <c>H:</c> field.
    /// </summary>
    public int HomedAxes { get; set; }

    /// <summary>Whether the controller reports status on its own.</summary>
    public bool AutoReportingEnabled { get; set; }

    /// <summary>Auto-report interval, in ms; 0 when disabled.</summary>
    public int AutoReportInterval { get; set; }

    // ── Semantic questions the job and the streamer ask, answered without naming a protocol ──

    /// <summary>The machine is driving the axes.</summary>
    public bool IsMoving => State is ControllerStatus.Run or ControllerStatus.Jog or ControllerStatus.Home;

    /// <summary>The controller stopped on its own and holds acknowledgements (feed hold, safety door).</summary>
    public bool IsMotionHeld => State is ControllerStatus.Hold or ControllerStatus.Door;

    /// <summary>The controller is parked on a manual tool change.</summary>
    public bool IsToolChangePending => State == ControllerStatus.Tool;

    /// <summary>The controller is locked in alarm; nothing sent now will be acknowledged.</summary>
    public bool IsAlarmed => State == ControllerStatus.Alarm;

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
