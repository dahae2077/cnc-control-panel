/*
 * CommunicationEnums.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Communication;

public enum StreamType
{
    Serial,
    Telnet,
    Tcp,
    WebSocket
}

public enum ResetMode
{
    None,
    DTR,
    RTS
}

public enum CommandState
{
    AwaitAck,
    DataReceived,
    ACK,
    NAK
}
