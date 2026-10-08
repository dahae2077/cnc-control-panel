/*
 * CommandArbiterTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2026-10-04
 */

using System.Diagnostics;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;

namespace GrblPilot.Core.Tests.Grbl;

/// <summary>
/// The link carries one command conversation at a time. A controller answers in order and its
/// "ok" says nothing about which command it belongs to, so a job streaming lines while the app
/// reads the settings counts the wrong acknowledgement and runs out of step
/// (docs/avalonia-app-review.md, finding D-7).
/// </summary>
public class CommandArbiterTests
{
    [Fact]
    public async Task AcquireAsync_WaitsForThePreviousLease()
    {
        using var arbiter = new CommandArbiter();
        IDisposable first = await arbiter.AcquireAsync();

        var second = arbiter.AcquireAsync();
        await Task.Delay(100);

        second.IsCompleted.Should().BeFalse("the link is still held");

        first.Dispose();

        using IDisposable lease = await second.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task Lease_DisposedTwice_ReleasesTheLinkOnce()
    {
        using var arbiter = new CommandArbiter();
        IDisposable lease = await arbiter.AcquireAsync();

        lease.Dispose();
        lease.Dispose();   // an unwinding caller and a cancellation both dispose it

        using IDisposable next = await arbiter.AcquireAsync().WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task CommandConversations_OnTheProtocol_AreSerialised()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);

        using var arbiter = new CommandArbiter();
        using var protocol = new GrblProtocol(stream, arbiter);

        // Somebody else holds the link: a program line must not go out.
        IDisposable held = await arbiter.AcquireAsync();

        Task sending = protocol.SendLineAsync("G1 X10");
        await Task.Delay(150);

        sending.IsCompleted.Should().BeFalse("no line may go out mid-conversation");
        stream.DidNotReceive().WriteCommand("G1 X10");

        held.Dispose();
        await sending.WaitAsync(TimeSpan.FromSeconds(2));

        stream.Received(1).WriteCommand("G1 X10");
    }

    [Fact]
    public async Task MultiLineCommand_HoldsTheLinkUntilItsResponseIsCollected()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);

        using var arbiter = new CommandArbiter();
        using var protocol = new GrblProtocol(stream, arbiter);

        // $$ collects until the controller goes quiet, so the link stays held for that long.
        Task<IReadOnlyList<string>> settings = protocol.SendAndCollectAsync(GrblConstants.CMD_GETSETTINGS);
        await Task.Delay(100);

        var line = protocol.SendLineAsync("G1 X10");
        await Task.Delay(100);
        line.IsCompleted.Should().BeFalse("the settings answer is still coming in");

        await settings.WaitAsync(TimeSpan.FromSeconds(5));
        await line.WaitAsync(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public async Task AcquireAsync_WithACancelledToken_Throws()
    {
        using var arbiter = new CommandArbiter();
        IDisposable held = await arbiter.AcquireAsync();
        using var cts = new CancellationTokenSource();

        Task<IDisposable> waiting = arbiter.AcquireAsync(cts.Token);
        cts.Cancel();

        await FluentActions.Awaiting(() => waiting)
            .Should().ThrowAsync<OperationCanceledException>();

        held.Dispose();
    }
}
