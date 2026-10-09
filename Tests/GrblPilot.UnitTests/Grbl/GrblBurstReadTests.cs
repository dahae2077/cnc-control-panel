/*
 * GrblBurstReadTests.cs - part of ioSender Core test library
 *
 * $# answers with a burst of lines — one per work coordinate system, then the tool table, then ok.
 * Reading it as a single line quietly loses everything but the first, which is what this pins.
 *
 * v0.01 / 2026-10-09
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Grbl;

public class GrblBurstReadTests
{
    private static ICommunicationStream CreateMockStream()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);
        return stream;
    }

    /// <summary>Feed the controller's answer lines, one event each, as the receive loop does.</summary>
    private static void Answer(ICommunicationStream stream, params string[] lines)
    {
        foreach (string line in lines)
            stream.DataReceived += Raise.Event<EventHandler<string>>(stream, line);
    }

    [Fact]
    public async Task LoadToolTableAsync_ReadsTheWholeBurstTheControllerAnswersWith()
    {
        var stream = CreateMockStream();
        using var protocol = new GrblProtocol(stream);

        Task<IReadOnlyList<ControllerToolEntry>> read = protocol.LoadToolTableAsync();
        await Task.Delay(100);

        Answer(stream,
            "[G54:10.000,20.000,30.000,0.000]",
            "[G92:0.000,0.000,0.000,0.000]",
            "[TLB:1:0.000,0.000,5.000:6.0:Drill 6mm]",
            "[TLB:7:0.000,0.000,-12.500:0.000:]",
            "ok");

        var tools = await read.WaitAsync(TimeSpan.FromSeconds(5));

        tools.Should().HaveCount(2, "the tool table is the last thing the burst carries");
        tools[1].ToolNumber.Should().Be(7);
        tools[1].Offset.Z.Should().Be(-12.5d);
    }

    [Fact]
    public async Task LoadWorkOffsetsAsync_ReadsEverySystemOfTheBurst()
    {
        var stream = CreateMockStream();
        using var protocol = new GrblProtocol(stream);

        Task<IReadOnlyDictionary<string, Point6D>> read = protocol.LoadWorkOffsetsAsync();
        await Task.Delay(100);

        Answer(stream,
            "[G54:10.000,20.000,30.000,0.000]",
            "[G56:-1.500,0.000,2.000,0.000]",
            "[G92:1.000,0.000,0.000,0.000]",
            "[TLB:1:0.000,0.000,5.000:6.0:Drill]",
            "ok");

        var offsets = await read.WaitAsync(TimeSpan.FromSeconds(5));

        offsets.Should().HaveCount(3, "every system the controller listed, not just the first");
        offsets["G56"].X.Should().Be(-1.5d);
        offsets["G92"].X.Should().Be(1d);
        offsets.Should().NotContainKey("TLB");
    }
}
