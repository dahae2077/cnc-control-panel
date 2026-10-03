/*
 * SerialCommunicationStreamTests.cs - part of ioSender test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;

namespace GrblPilot.Core.Tests.Infrastructure;

public class SerialCommunicationStreamTests
{
    [Fact]
    public void Constructor_InvalidPort_DoesNotThrow()
    {
        // 생성자는 예외를 던지지 않음 — Open 시 예외 발생
        var stream = new SerialCommunicationStream("COM_NONEXISTENT", 9600);
        stream.Should().NotBeNull();
        stream.Type.Should().Be(StreamType.Serial);
        stream.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void Constructor_UnopenablePort_StreamStaysClosed()
    {
        // 빌드 머신에 COM1이 존재할 수 있으므로 열 수 없는 포트명을 사용한다.
        var stream = new SerialCommunicationStream("COM_NONEXISTENT", 115200);
        stream.IsOpen.Should().BeFalse();
        stream.Type.Should().Be(StreamType.Serial);
        stream.State.Should().Be(CommandState.ACK);
    }

    [Fact]
    public void Dispose_NotOpen_DoesNotThrow()
    {
        var stream = new SerialCommunicationStream("COM_NONEXISTENT", 9600);
        stream.Dispose();
        stream.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void WriteCommand_NotOpen_DoesNotThrow()
    {
        var stream = new SerialCommunicationStream("COM_NONEXISTENT", 9600);
        stream.WriteCommand("G0 X10");
        // 닫힌 포트에 쓰기는 예외를 던지지 않아야 함
    }

    [Fact]
    public void Constructor_NonNumericPortParams_DoesNotThrow()
    {
        // Settings may still hold the "COMn" placeholder; a bad parameter string
        // must be reported through LastError instead of throwing.
        var stream = new SerialCommunicationStream("COM1:abc,N,8,1");

        stream.IsOpen.Should().BeFalse();
        stream.LastError.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void PurgeQueue_NotOpen_DoesNotThrow()
    {
        var stream = new SerialCommunicationStream("COM_NONEXISTENT", 9600);
        stream.PurgeQueue();
        // 포트가 열려 있지 않아도 예외를 던지지 않아야 함
    }
}
