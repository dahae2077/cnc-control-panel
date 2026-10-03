/*
 * CommunicationServiceTests.cs - part of ioSender test library
 *
 * v0.01 / 2025-06-20
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using GrblPilot.Infrastructure;

namespace GrblPilot.Core.Tests.Infrastructure;

public class CommunicationServiceTests
{
    private readonly CommunicationService _service;
    private readonly IStreamFactory _factory;
    private readonly IGrblProtocol _grbl;

    public CommunicationServiceTests()
    {
        _factory = Substitute.For<IStreamFactory>();
        _grbl = Substitute.For<IGrblProtocol>();
        _service = new CommunicationService(_factory, _grbl);
    }

    [Fact]
    public void Ctor_NoActiveStream()
    {
        _service.ActiveStream.Should().BeNull();
    }

    [Fact]
    public async Task ConnectAsync_Serial_FailedConnect_ClearsStream()
    {
        // COM99 doesn't exist — connection fails, stream should be cleared
        await _service.ConnectAsync(StreamType.Serial, "COM99:115200");
        _service.ActiveStream.Should().BeNull();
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
}
