/*
 * CommunicationServiceTests.cs - part of ioSender test library
 *
 * v0.02 / 2026-10-09
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;

namespace GrblPilot.Core.Tests.Infrastructure;

public class CommunicationServiceTests
{
    private readonly CommunicationService _service;
    private readonly IStreamFactory _factory;
    private readonly IControllerProtocol _controller;

    public CommunicationServiceTests()
    {
        _factory = Substitute.For<IStreamFactory>();
        _controller = Substitute.For<IControllerProtocol>();
        _service = new CommunicationService(Connectors(_factory), _controller);
    }

    /// <summary>The connectors the production registration installs, wired to <paramref name="factory"/>.</summary>
    private static IStreamConnector[] Connectors(IStreamFactory factory) =>
    [
        new SerialStreamConnector(factory),
        new TelnetStreamConnector(factory, StreamType.Telnet, 23),
        new TelnetStreamConnector(factory, StreamType.Tcp, 5000),
        new WebSocketStreamConnector(factory),
    ];

    [Fact]
    public void Ctor_NoActiveStream()
    {
        _service.ActiveStream.Should().BeNull();
    }

    [Fact]
    public async Task ConnectAsync_Serial_FailedConnect_ClearsStream()
    {
        // COM99 doesn't exist — connection fails, stream should be cleared. The real factory is used:
        // a substitute cannot produce a stream that fails to open.
        var service = new CommunicationService(
            Connectors(new StreamFactory()), Substitute.For<IControllerProtocol>());

        await service.ConnectAsync(StreamType.Serial, "COM99");

        service.ActiveStream.Should().BeNull();
    }

    [Fact]
    public void WriteCommand_NoStream_DoesNotThrow()
    {
        _service.WriteCommand("G0 X10");
        // 조용히 무시 — 예외 없음
    }

    [Fact]
    public void WriteByte_NoStream_DoesNotThrow()
    {
        _service.WriteByte(0x18);
        // 조용히 무시 — 예외 없음
    }

    [Fact]
    public async Task DisconnectAsync_NoStream_DoesNotThrow()
    {
        await _service.DisconnectAsync();
        // 예외 없이 완료되면 성공
    }

    [Fact]
    public void Dispose_CleansUp()
    {
        _service.Dispose();
        _service.ActiveStream.Should().BeNull();
    }

    [Fact]
    public async Task ConnectAsync_WebSocket_FailedConnect_ClearsStream()
    {
        // Nothing listens on port 1, so the WebSocket handshake fails and the stream is dropped. Uses
        // the real factory: the substitute one cannot produce a stream to fail to open.
        var service = new CommunicationService(
            Connectors(new StreamFactory()), Substitute.For<IControllerProtocol>());

        await service.ConnectAsync(StreamType.WebSocket, "ws://127.0.0.1:1/");

        service.ActiveStream.Should().BeNull();
        service.LastError.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task ConnectAsync_WebSocket_BareHostPort_IsTurnedIntoAUrl()
    {
        // The dialog can hand over "host:port" without the scheme; the connector prefixes ws:// itself.
        var service = new CommunicationService(
            Connectors(new StreamFactory()), Substitute.For<IControllerProtocol>());

        await service.ConnectAsync(StreamType.WebSocket, "127.0.0.1:1");

        service.ActiveStream.Should().BeNull("nothing listens on port 1");
        service.LastError.Should().NotBeNullOrEmpty();
    }
}
