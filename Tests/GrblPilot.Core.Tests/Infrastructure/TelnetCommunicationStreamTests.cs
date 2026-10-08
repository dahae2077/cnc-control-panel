/*
 * TelnetCommunicationStreamTests.cs - part of ioSender test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;

namespace GrblPilot.Core.Tests.Infrastructure;

public class TelnetCommunicationStreamTests
{
    [Fact]
    public void Constructor_ValidHost_StoresSettings()
    {
        var stream = new TelnetCommunicationStream("192.168.1.1", 23);
        stream.IsOpen.Should().BeFalse();
        stream.Type.Should().Be(StreamType.Telnet);
    }

    [Fact]
    public void Dispose_NotOpen_DoesNotThrow()
    {
        var stream = new TelnetCommunicationStream("localhost", 23);
        stream.Dispose();
        stream.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void WriteCommand_NotOpen_DoesNotThrow()
    {
        var stream = new TelnetCommunicationStream("localhost", 23);
        stream.WriteCommand("G0 X10");
    }
}
