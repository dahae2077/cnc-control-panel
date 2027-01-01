/*
 * IMachineState.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Machine;

/// <summary>
/// Machine state model — coordinate systems, offsets, modal state.
/// </summary>
public interface IMachineState
{
    // Position
    Point6D MachinePosition { get; }
    Point6D WorkPosition { get; }

    /// <summary>
    /// Machine travel (the envelope the axes can reach), from the controller's settings.
    /// Zero until it has been read.
    /// </summary>
    /// <remarks>
    /// Grbl's machine origin sits at the front-left corner on top of the travel: the reachable
    /// box is X/Y in <c>[0, travel]</c> and Z in <c>[-travel, 0]</c>.
    /// </remarks>
    Point6D MaxTravel { get; }

    /// <summary>
    /// Spindle speed range in RPM, from the controller's settings (<c>$31</c> minimum, <c>$30</c>
    /// maximum). Zero until it has been read.
    /// </summary>
    /// <remarks>
    /// A spindle slider has to be scaled against something the controller actually allows: a machine
    /// whose <c>$30</c> is 24000 and one whose is 8000 must not share a 0–10000 track.
    /// </remarks>
    double SpindleMinRPM { get; }

    /// <inheritdoc cref="SpindleMinRPM" />
    double SpindleMaxRPM { get; }

    /// <summary>
    /// Maximum axis feed rate read from the controller's settings (<c>$110</c>–<c>$112</c>), in
    /// mm/min. Zero until it has been read.
    /// </summary>
    double MaxFeedRate { get; }

    /// <summary>
    /// Live feed rate the controller reports, in program units per minute. Zero until a report
    /// carries one; read by <c>#&lt;_feed&gt;</c>.
    /// </summary>
    double FeedRate { get; }

    /// <summary>
    /// Live spindle speed the controller reports, in RPM. Zero until a report carries one; read by
    /// <c>#&lt;_rpm&gt;</c>.
    /// </summary>
    double SpindleRPM { get; }

    /// <summary>
    /// Feed override the controller reports, in percent (<c>100</c> = no override). Starts at 100;
    /// read by <c>#&lt;_feed_override&gt;</c>.
    /// </summary>
    double FeedOverride { get; }

    /// <inheritdoc cref="FeedOverride" />
    double SpindleOverride { get; }

    /// <summary>
    /// Whether the controller is holding feed — its status is hold or the safety door is open, or
    /// the hold input is asserted. Read by <c>#&lt;_feed_hold&gt;</c>.
    /// </summary>
    bool FeedHold { get; }

    /// <summary>
    /// Whether the controller reports the machine as homed — referenced to its machine origin.
    /// Read by <c>#&lt;_homed_state&gt;</c>.
    /// </summary>
    Protocol.HomedState HomedState { get; }

    /// <summary>
    /// Which axes the controller reports as homed, as a bitmask (X = 1, Y = 2, Z = 4, A = 8, …).
    /// Read by <c>#&lt;_homed_axes&gt;</c>.
    /// </summary>
    int HomedAxes { get; }

    /// <summary>
    /// Where the last probe stopped, as the controller reported it in <c>[PRB:…]</c>. All zero
    /// until a probe has reported; read by <c>#5061</c>–<c>#5069</c>.
    /// </summary>
    Point6D ProbePosition { get; }

    /// <summary>
    /// Whether the last probe that reported tripped (<c>[PRB:…:1]</c>). Read by <c>#5070</c>.
    /// </summary>
    bool ProbeSucceeded { get; }

    /// <summary>
    /// Tool the controller reports as loaded — its <c>T:</c> field, where <c>0</c> means none
    /// (<c>T0</c> unloads). Read by <c>#5400</c> and <c>#&lt;_current_tool&gt;</c>.
    /// </summary>
    int CurrentTool { get; }

    /// <summary>
    /// Code the controller reported the loaded tool under — a number for most, a name where the
    /// controller lets tools be named (<c>T:probe</c>). Empty when none is loaded. Read by
    /// <c>#&lt;_selected_tool&gt;</c> through <c>IMachine.SelectedTool</c>.
    /// </summary>
    string ToolCode { get; }

    // Modal state
    MotionMode MotionMode { get; }
    DistanceMode DistanceMode { get; }
    FeedRateMode FeedRateMode { get; }
    Plane Plane { get; }
    IJKMode IJKMode { get; }
    Units Units { get; }
    SpindleState SpindleState { get; }
    CoolantState CoolantState { get; }

    /// <summary>Coordinate system the program is working in (G54…G59).</summary>
    CoordinateSystem ActiveCoordinateSystem { get; }

    // Offsets / scaling
    Point6D GetG92Offset();
    Point6D GetToolOffset();
    Point6D GetScaleFactors();
    double GetRotation();

    // State changes
    void SetCoordinateSystem(int index);
    void SetG92Offset(Point6D offset);
    void SetToolOffset(Point6D offset);
    void SetScaleFactors(Point6D scale);

    /// <summary>Record the machine position a status report shows.</summary>
    void SetMachinePosition(Point6D position);

    /// <summary>Record the machine travel read from the controller's settings.</summary>
    void SetMaxTravel(Point6D travel);

    /// <summary>Record the spindle speed range read from the controller's settings.</summary>
    void SetSpindleRange(double minRPM, double maxRPM);

    /// <summary>Record the maximum feed rate read from the controller's settings.</summary>
    void SetMaxFeedRate(double maxFeedRate);

    /// <summary>Record the live feed rate a status report shows.</summary>
    void SetFeedRate(double feedRate);

    /// <summary>Record the live spindle speed a status report shows.</summary>
    void SetSpindleRPM(double rpm);

    /// <summary>Record the override percentages a status report shows.</summary>
    /// <param name="feedPercent">Feed override, in percent.</param>
    /// <param name="spindlePercent">Spindle override, in percent.</param>
    void SetOverrides(double feedPercent, double spindlePercent);

    /// <summary>Record whether the controller is holding feed.</summary>
    void SetFeedHold(bool hold);

    /// <summary>Record the homing state and the homed axes a status report shows.</summary>
    /// <param name="state">Whether the machine is homed.</param>
    /// <param name="axes">Bitmask of the homed axes (X = 1, Y = 2, Z = 4, …).</param>
    void SetHomed(Protocol.HomedState state, int axes);

    /// <summary>Record where a probe the controller reported stopped, and whether it tripped.</summary>
    /// <param name="position">Where the probe stopped, as the controller reported it.</param>
    /// <param name="success">Whether the probe tripped.</param>
    void SetProbeResult(Point6D position, bool success);

    /// <summary>Record the tool a status report shows as loaded.</summary>
    /// <param name="tool">The tool number; <c>0</c> when no tool is loaded.</param>
    void SetCurrentTool(int tool);

    /// <summary>Record the code a status report gave for the loaded tool.</summary>
    /// <param name="code">The code the controller reported; empty when no tool is loaded.</param>
    void SetToolCode(string code);

    /// <summary>Record the coordinate system the controller reports it is working in.</summary>
    void SetActiveCoordinateSystem(CoordinateSystem system);

    /// <summary>Record the spindle direction a status report shows.</summary>
    void SetSpindleState(SpindleState state);

    /// <summary>Record the coolant outputs a status report shows.</summary>
    void SetCoolantState(CoolantState state);

    void Reset();
}
