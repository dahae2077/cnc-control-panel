/*
 * GrblEnums.cs - part of ioSender Core library
 *
 * Grbl-specific enumerations. The protocol-neutral ones (states, signals, homed state) live in
 * GrblPilot.Core.Protocol.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Grbl;

/// <summary>What a grblHAL override encoder (MPG dial) drives.</summary>
public enum GrblEncoderMode
{
    Unknown = 0,
    FeedRate = 1,
    RapidRate = 2,
    SpindleRPM = 3
}

/// <summary>Torch height control signals a plasma controller reports.</summary>
[Flags]
public enum THCSignals : int
{
    Off = 0,
    ArcOk = 1 << 0,
    THCEnabled = 1 << 1,
    THCActive = 1 << 2,
    TorchOn = 1 << 3,
    OhmicProbe = 1 << 4,
    VelocityLock = 1 << 5,
    VoidLock = 1 << 6,
    Down = 1 << 7,
    Up = 1 << 8,
    Breakaway = 1 << 9,
    FloatSwitch = 1 << 10
}

/// <summary>Probe inputs a controller exposes.</summary>
[Flags]
public enum Probes : int
{
    None = 0,
    Standard = 1 << 0,
    Toolsetter = 1 << 1,
    Probe2 = 1 << 2
}
