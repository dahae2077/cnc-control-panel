/*
 * ProtocolEnums.cs - part of ioSender Core library
 *
 * Protocol-neutral enumerations shared by every controller protocol implementation.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Protocol;

/// <summary>
/// The controller's own state, as a status report carries it. The names are the states a CNC
/// controller reports; a protocol that has no equivalent simply never reports one.
/// </summary>
public enum ControllerStatus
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

/// <summary>Whether the machine knows where it is.</summary>
public enum HomedState
{
    Unknown = 0,
    NotHomed,
    Homed
}

/// <summary>Input signals a controller reports (limit switches, probe, E-stop, …).</summary>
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

/// <summary>Which coolant a controller is asked to toggle.</summary>
public enum CoolantKind
{
    Flood,
    Mist
}

/// <summary>Which way a spindle turns.</summary>
public enum SpindleDirection
{
    Off,
    Clockwise,
    CounterClockwise
}

/// <summary>
/// What an incoming response line means to the sender's flow control. The protocol decides what an
/// acknowledgement and a rejection look like on its own wire; the streamer only acts on the meaning.
/// </summary>
public enum ResponseKind
{
    /// <summary>Chatter: a message, a status report, anything that answers nothing.</summary>
    Other,

    /// <summary>The controller accepted the line it was sent.</summary>
    Acknowledgement,

    /// <summary>The controller refused it (an error or an alarm).</summary>
    Rejection
}

/// <summary>What a line the app sent was, for a trace that wants to hide its own heartbeat.</summary>
public enum SentKind
{
    Other,

    /// <summary>A status report request — the app's polling, not an operator action.</summary>
    StatusRequest
}

/// <summary>
/// Data type of a controller setting, driving how its value is edited and formatted.
/// </summary>
public enum ControllerSettingDataType
{
    BOOL = 0,
    BITFIELD,
    XBITFIELD,
    RADIOBUTTONS,
    AXISMASK,
    INTEGER,
    FLOAT,
    TEXT,
    PASSWORD,
    IP4
}
