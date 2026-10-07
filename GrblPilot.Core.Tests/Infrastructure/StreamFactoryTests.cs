/*
 * StreamFactoryTests.cs - part of ioSender test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;

namespace GrblPilot.Core.Tests.Infrastructure;

public class StreamFactoryTests
{
    private readonly IStreamFactory _factory = new StreamFactory();

    [Fact]
    public void CreateSerial_ReturnsSerialStream()
    {
        // 존재할 수 없는 포트명을 써서 빌드 머신의 COM 포트 유무에 의존하지 않게 한다.
        // 생성자는 Open 실패를 삼키고 닫힌 스트림을 돌려줘야 한다.
        var stream = _factory.CreateSerial("COM_NONEXISTENT", 115200);

        stream.Should().BeOfType<SerialCommunicationStream>();
        stream.Type.Should().Be(StreamType.Serial);
        stream.IsOpen.Should().BeFalse();
        ((SerialCommunicationStream)stream).LastError.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void CreateTelnet_ReturnsTelnetStream()
    {
        var stream = _factory.CreateTelnet("192.168.1.1", 23);
        stream.Should().BeOfType<TelnetCommunicationStream>();
        stream.Type.Should().Be(StreamType.Telnet);
        stream.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void CreateTcp_ReturnsTcpStream()
    {
        var stream = _factory.CreateTcp("192.168.1.1", 5000);
        stream.Should().BeOfType<TelnetCommunicationStream>();
        stream.Type.Should().Be(StreamType.Tcp);
        stream.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void CreateWebSocket_ReturnsWebSocketStream()
    {
        var stream = _factory.CreateWebSocket("ws://192.168.1.1:81");

        stream.Should().BeOfType<WebSocketCommunicationStream>();
        stream.Type.Should().Be(StreamType.WebSocket);
        stream.IsOpen.Should().BeFalse();
    }
}
