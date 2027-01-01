using FluentAssertions;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;
using NSubstitute;
using Xunit;

namespace GrblPilot.UnitTests.Communication;

public class GrblProtocolReconnectTests
{
    [Fact]
    public async Task SetStream_CancelsPendingResponsesFromPreviousLink()
    {
        var oldStream = Substitute.For<ICommunicationStream>();
        oldStream.IsOpen.Returns(true);
        var newStream = Substitute.For<ICommunicationStream>();
        newStream.IsOpen.Returns(true);

        using var protocol = new GrblProtocol(oldStream);

        Task<string> pending = protocol.SendAndWaitAsync("G4 P0", CancellationToken.None);

        protocol.SetStream(newStream);

        string result = await pending.WaitAsync(TimeSpan.FromSeconds(1));
        result.Should().BeEmpty(
            "stale commands awaiting a reply on the dropped link must cancel immediately instead of waiting for the 5 s timeout or bleeding into the new link");
    }
}
