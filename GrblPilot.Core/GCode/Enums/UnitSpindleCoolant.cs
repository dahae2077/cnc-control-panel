/*
 * UnitSpindleCoolant.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.GCode.Enums;

public enum Units
{
    Imperial = 0,
    Metric
}

[Flags]
public enum SpindleState : int
{
    Off = 1 << 0,
    CW = 1 << 1,
    CCW = 1 << 2
}

[Flags]
public enum CoolantState : int
{
    Off = 0,
    Flood = 1 << 0,
    Mist = 1 << 1,
    Shower = 1 << 2
}
