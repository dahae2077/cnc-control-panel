/*
 * GrblEnums.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Grbl;

public enum GrblStates
{
    Unknown = 0,
    Idle,
    Run,
    Tool,
    Hold,
    Home,
    Check,
    Jog,
    Alarm,
    Door,
    Sleep
}

public enum GrblMode
{
    Normal = 0,
    Laser,
    Lathe
}

public enum GrblEncoderMode
{
    Unknown = 0,
    FeedRate = 1,
    RapidRate = 2,
    SpindleRPM = 3
}

public enum StreamingState
{
    NoFile = 0,
    Idle,
    Send,
    SendMDI,
    Home,
    Halted,
    FeedHold,
    ToolChange,
    Start,
    Stop,
    Paused,
    JobFinished,
    Reset,
    AwaitResetAck,
    Disabled,
    Error
}

public enum HomedState
{
    Unknown = 0,
    NotHomed,
    Homed
}

public enum SDState
{
    Unmounted = 0,
    Mounted = 1,
    Undetected = 2,
    Detected = 3
}

[Flags]
public enum Signals : int
{
    Off = 0,
    LimitX = 1 << 0,
    LimitY = 1 << 1,
    LimitZ = 1 << 2,
    LimitA = 1 << 3,
    LimitB = 1 << 4,
    LimitC = 1 << 5,
    LimitU = 1 << 6,
    LimitV = 1 << 7,
    LimitW = 1 << 8,
    EStop = 1 << 9,
    Probe = 1 << 10,
    Reset = 1 << 11,
    SafetyDoor = 1 << 12,
    Hold = 1 << 13,
    CycleStart = 1 << 14,
    BlockDelete = 1 << 15,
    OptionalStop = 1 << 16,
    ProbeDisconnected = 1 << 17,
    MotorWarning = 1 << 18,
    MotorFault = 1 << 19
}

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

[Flags]
public enum Probes : int
{
    None = 0,
    Standard = 1 << 0,
    Toolsetter = 1 << 1,
    Probe2 = 1 << 2
}
