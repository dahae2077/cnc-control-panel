/*
 * GrblProtocolTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2026-06-19
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;

namespace GrblPilot.Core.Tests.Grbl;

public class GrblProtocolTests
{
    private static ICommunicationStream CreateMockStream()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);
        return stream;
    }

    [Fact]
    public async Task SendRealTimeCommand_SendsByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.SendRealTimeCommandAsync(GrblConstants.CMD_RESET);

        stream.Received(1).WriteByte(GrblConstants.CMD_RESET);
        protocol.Dispose();
    }

    [Fact]
    public async Task SendLineAsync_AppendsNewline()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.SendLineAsync("G0 X10");

        stream.Received(1).WriteCommand("G0 X10");
        protocol.Dispose();
    }

    [Fact]
    public async Task SoftResetAsync_SendsResetByte()
    {
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        await protocol.SoftResetAsync();

        stream.Received(1).WriteByte(GrblConstants.CMD_RESET);
        protocol.Dispose();
    }

    [Fact]
    public async Task GetFirmwareInfoAsync_SendsDollarI()
    {
        var stream = CreateMockStream();
        // When WriteCommand is called, raise DataReceived to complete the awaiting TCS
        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(callInfo =>
              {
                  stream.DataReceived += Raise.Event<EventHandler<string>>(
                      stream, "[VER:1.3b.20201109:someid]");
              });

        var protocol = new GrblProtocol(stream);

        var result = await protocol.GetFirmwareInfoAsync();

        stream.Received(1).WriteCommand(GrblConstants.CMD_GETINFO_EXTENDED);
        result.Should().NotBeNull();
        protocol.Dispose();
    }

    [Fact]
    public async Task LoadSettingsAsync_ParsesResponse()
    {
        var stream = CreateMockStream();
        var esResponse = "0|0|Step pulse|us|5|###0.000|3|100\n1|0|Step idle|ms|5|###0|0|255\n";
        var dollarDollarResponse = "$0=10.000\n$1=255\n";
        var egResponse = "0|Motor control\nok\n";

        int callCount = 0;
        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(callInfo =>
              {
                  string cmd = callInfo.Arg<string>();
                  string response = callCount switch
                  {
                      0 => esResponse,           // $ES
                      1 => dollarDollarResponse, // $$
                      2 => egResponse,           // $EG
                      _ => string.Empty
                  };
                  callCount++;

                  // Fire DataReceived per line (like real stream does)
                  foreach (var line in response.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                  {
                      stream.DataReceived += Raise.Event<EventHandler<string>>(stream, line);
                  }
              });

        var protocol = new GrblProtocol(stream);

        var settings = await protocol.LoadSettingsAsync();

        stream.Received().WriteCommand(GrblConstants.CMD_GETSETTINGSDETAILS);
        stream.Received().WriteCommand(GrblConstants.CMD_GETSETTINGS);
        stream.Received().WriteCommand(GrblConstants.CMD_GETSETTINGSGROUPS);
        settings.Should().HaveCount(2);
        settings[0].Id.Should().Be(0);
        settings[0].Name.Should().Be("Step pulse");
        settings[0].Value.Should().Be("10.000");
        settings[0].GroupName.Should().Be("Motor control");
        settings[1].Id.Should().Be(1);
        settings[1].Name.Should().Be("Step idle");
        settings[1].Value.Should().Be("255");
        protocol.Dispose();
    }

    [Fact]
    public async Task ACommandThatWasAbandoned_DoesNotSwallowTheNextAnswer()
    {
        // A command whose wait times out stays in the pending queue unless it is taken out: the next
        // line the controller sent went to that dead waiter, and the command actually waiting for it
        // timed out in turn. One lost answer poisoned every exchange after it.
        var stream = CreateMockStream();
        var protocol = new GrblProtocol(stream);

        // Nothing answers this one, and the caller gives up quickly.
        using (var abandoned = new CancellationTokenSource(TimeSpan.FromMilliseconds(50)))
        {
            string timedOut = await protocol.SendAndWaitAsync(GrblConstants.CMD_GETINFO, abandoned.Token);

            timedOut.Should().BeEmpty("the command was never answered");
        }

        // The next command is answered normally.
        stream.When(x => x.WriteCommand(Arg.Any<string>()))
              .Do(_ => stream.DataReceived += Raise.Event<EventHandler<string>>(stream, "ok"));

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));

        string answer = await protocol.SendAndWaitAsync(GrblConstants.CMD_GETSETTINGS, cts.Token);

        answer.Should().Be("ok", "the abandoned waiter must not eat this answer");

        protocol.Dispose();
    }
}
