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

    /// <summary>Record the coordinate system the controller reports it is working in.</summary>
    void SetActiveCoordinateSystem(CoordinateSystem system);

    /// <summary>Record the spindle direction a status report shows.</summary>
    void SetSpindleState(SpindleState state);

    /// <summary>Record the coolant outputs a status report shows.</summary>
    void SetCoolantState(CoolantState state);

    void Reset();
}
