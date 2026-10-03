/*
 * ICommunicationStream.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Communication;

/// <summary>
/// Abstract communication stream interface.
/// Implementations: Serial, Telnet, WebSocket.
/// </summary>
public interface ICommunicationStream : IDisposable
{
    bool IsOpen { get; }
    int OutCount { get; }
    StreamType Type { get; }
    CommandState State { get; set; }

    // Low-level I/O
    int ReadByte();
    void WriteByte(byte data);
    void WriteBytes(byte[] bytes, int length);

    // High-level
    void WriteCommand(string command);
    void PurgeQueue();

    // Events
    event EventHandler<string> DataReceived;
}
