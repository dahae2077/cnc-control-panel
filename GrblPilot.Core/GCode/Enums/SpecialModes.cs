/*
 * SpecialModes.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.GCode;

public enum Dialect
{
    Grbl,
    GrblHAL,
    LinuxCNC
}

public enum ToolLengthOffset
{
    Cancel = 0,         // G49 (Default: Must be zero)
    Enable = 1,         // G43
    EnableDynamic = 2,  // G43.1
    ApplyAdditional = 3 // G43.2
}

[Flags]
public enum ThreadTaper : int
{
    None = 0,
    Entry = 1 << 0,
    Exit = 1 << 1,
    Both = Entry | Exit
}

[Flags]
public enum LatheMode : int
{
    Disabled = 0,
    Diameter = 1,
    Radius = 2
}

public enum Direction
{
    Positive = 0,
    Negative
}

public enum InputWaitMode
{
    Immediate = 0,
    Rise,
    Fall,
    High,
    Low
}
