/*
 * PlaneDistanceMode.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.GCode.Enums;

public enum Plane
{
    XY,
    XZ,
    YZ
}

public enum DistanceMode
{
    Absolute,
    Incremental
}

public enum FeedRateMode
{
    InverseTime,    // G93
    UnitsPerMin,    // G94 — default
    UnitsPerRev     // G95
}

public enum IJKMode
{
    Absolute,
    Incremental
}
