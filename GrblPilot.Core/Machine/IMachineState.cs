/*
 * IMachineState.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;

namespace GrblPilot.Core.Machine;

/// <summary>
/// Machine state model — coordinate systems, offsets, modal state.
/// </summary>
public interface IMachineState
{
    // Position
    Point6D MachinePosition { get; }
    Point6D WorkPosition { get; }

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
    void Reset();
}
