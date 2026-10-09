using System.Collections.Concurrent;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Macros;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Macros;

/// <summary>
/// A macro's lines on the link: one at a time, each waiting for the controller's acknowledgement, and
/// nothing after a line the controller refused or never answered. The fake protocol classifies its
/// lines with the real Grbl classifier, so what counts as an acknowledgement is exercised here too.
/// </summary>
public class MacroRunnerTests
{
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();
    private readonly ConcurrentQueue<string> _sent = new();

    public MacroRunnerTests()
    {
        _controller.ClassifyResponse(Arg.Any<string>())
                   .Returns(call => GrblResponseClassifier.Classify(call.Arg<string>()));

        _controller.When(protocol => protocol.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
                   .Do(call => _sent.Enqueue(call.Arg<string>()));
    }

    private MacroRunner Create(TimeSpan? ackTimeout = null) =>
        new(new GCodeStreamer(_controller, ackTimeout ?? TimeSpan.FromSeconds(2)));

    /// <summary>What the controller answers next — one line, as it would arrive on the link.</summary>
    private void Answer(string response) =>
        _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, response);

    [Fact]
    public async Task OneLine_GoesOutAndCompletes()
    {
        var runner = Create();
        Task<MacroRunOutcome> run = runner.RunAsync("G28");

        Answer("ok");

        (await run).Should().Be(MacroRunOutcome.Completed);
        _sent.Should().Equal("G28");
    }

    /// <summary>
    /// The heart of it: the second line of a macro may not go out before the controller answered the
    /// first. A controller counts lines, so two outstanding lines cannot be told apart.
    /// </summary>
    [Fact]
    public async Task EachLine_WaitsForTheOneBeforeIt()
    {
        var runner = Create(TimeSpan.FromSeconds(5));
        Task<MacroRunOutcome> run = runner.RunAsync("G0 X0\nG0 Y0");

        await Task.Delay(50);
        _sent.Should().Equal(["G0 X0"], "the second line must wait for the first line's ok");

        Answer("ok");
        await Task.Delay(50);
        _sent.Should().Equal("G0 X0", "G0 Y0");

        Answer("ok");
        (await run.WaitAsync(TimeSpan.FromSeconds(2))).Should().Be(MacroRunOutcome.Completed);
    }

    /// <summary>
    /// A body typed into a multi-line box is full of blank lines. Nothing is transmitted for one, so
    /// no acknowledgement can arrive for it — and waiting for one would stall the macro until its
    /// timeout.
    /// </summary>
    [Fact]
    public async Task BlankLines_AreSkipped()
    {
        var runner = Create();
        Task<MacroRunOutcome> run = runner.RunAsync("G28\n\n  \nM5");

        // Two real lines: answer them as they arrive.
        for (int i = 0; i < 2; i++)
        {
            await Task.Delay(30);
            Answer("ok");
        }

        (await run.WaitAsync(TimeSpan.FromSeconds(2))).Should().Be(MacroRunOutcome.Completed);
        _sent.Should().Equal("G28", "M5");
    }

    [Fact]
    public async Task ARejectedLine_StopsTheMacro()
    {
        var runner = Create(TimeSpan.FromMilliseconds(200));
        Task<MacroRunOutcome> run = runner.RunAsync("G99\nG0 X0");

        await Task.Delay(30);
        Answer("error:20");

        (await run.WaitAsync(TimeSpan.FromSeconds(2))).Should().Be(MacroRunOutcome.Rejected);
        _sent.Should().Equal(["G99"],
            "the rest of a macro whose beginning did not happen must not be sent");
    }

    [Fact]
    public async Task ALineThatIsNeverAnswered_StopsTheMacro()
    {
        var runner = Create(TimeSpan.FromMilliseconds(60));
        Task<MacroRunOutcome> run = runner.RunAsync("G28\nM5");

        (await run.WaitAsync(TimeSpan.FromSeconds(2))).Should().Be(MacroRunOutcome.TimedOut);
        _sent.Should().Equal("G28");
    }

    [Fact]
    public async Task Cancelling_Throws()
    {
        var runner = Create(TimeSpan.FromSeconds(30));
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(TimeSpan.FromMilliseconds(40));

        var act = async () => await runner.RunAsync("G28", cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    /// <summary>Nothing to send is not a failure — an empty macro is a button that does nothing.</summary>
    [Fact]
    public async Task AnEmptyBody_CompletesWithoutSending()
    {
        (await Create().RunAsync("   ")).Should().Be(MacroRunOutcome.Completed);
        _sent.Should().BeEmpty();
    }
}
