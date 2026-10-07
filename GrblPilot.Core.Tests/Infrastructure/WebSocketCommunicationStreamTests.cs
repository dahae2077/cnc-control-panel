/*
 * WebSocketCommunicationStreamTests.cs - part of ioSender test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;

namespace GrblPilot.Core.Tests.Infrastructure;

public class WebSocketCommunicationStreamTests
{
    [Fact]
    public void Constructor_ValidUrl_StoresSettings()
    {
        var stream = new WebSocketCommunicationStream("ws://192.168.1.1:81");
        stream.IsOpen.Should().BeFalse();
        stream.Type.Should().Be(StreamType.WebSocket);
    }

    [Fact]
    public void Dispose_NotOpen_DoesNotThrow()
    {
        var stream = new WebSocketCommunicationStream("ws://localhost:8080");
        stream.Dispose();
        stream.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void WriteCommand_NotOpen_DoesNotThrow()
    {
        var stream = new WebSocketCommunicationStream("ws://localhost:8080");
        stream.WriteCommand("G0 X10");
    }
}
