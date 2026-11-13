/*
 * GrblProtocolGuardTests.cs - part of GrblPilot unit tests
 *
 * The guard is only worth having if the protocol consults it. These tests hold the protocol to
 * that: an out-of-envelope jog and a raw motion line are refused before they reach the stream.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;
using GrblPilot.Core.Safety;

namespace GrblPilot.UnitTests.Grbl;

public class GrblProtocolGuardTests
{
    private static (GrblProtocol Protocol, ICommunicationStream Stream) Build()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);

        var guard = new MotionSafetyGuard();
        guard.Arm(new Point6D { X = 10, Y = 10, Z = 10 });

        return (new GrblProtocol(stream, motionGuard: guard), stream);
    }

    [Fact]
    public async Task An_out_of_envelope_jog_never_reaches_the_stream()
    {
        var (protocol, stream) = Build();

        Func<Task> jog = () => protocol.JogAsync(new JogCommand('X', 6, 300));

        await jog.Should().ThrowAsync<MotionSafetyException>();
        stream.DidNotReceive().WriteCommand(Arg.Any<string>());
    }

    [Fact]
    public async Task An_allowed_jog_is_sent_as_a_jog_line()
    {
        var (protocol, stream) = Build();

        await protocol.JogAsync(new JogCommand('X', 1, 300));

        stream.Received(1).WriteCommand("$J=G91 X1.000 F300");
    }

    [Fact]
    public async Task A_raw_motion_line_is_refused_while_guarded()
    {
        var (protocol, stream) = Build();

        Func<Task> send = () => protocol.SendLineAsync("G0 X100");

        await send.Should().ThrowAsync<MotionSafetyException>();
        stream.DidNotReceive().WriteCommand(Arg.Any<string>());
    }
}
