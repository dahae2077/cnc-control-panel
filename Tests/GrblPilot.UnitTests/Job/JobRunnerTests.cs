using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Job;

/// <summary>
/// Tests for JobRunner: stop-and-wait streaming where a line is only sent after
/// the controller acknowledged the previous one.
/// </summary>
public class JobRunnerTests
{
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();
    private readonly List<string> _sent = new();
    private readonly string _file;

    /// <summary>
    /// Responses the fake controller returns for a sent line. Reassigned per test;
    /// the "when/do" hook itself is installed only once so it never stacks.
    /// </summary>
    private Func<string, IEnumerable<string>> _responder = _ => new[] { "ok" };

    public JobRunnerTests()
    {
        // The streamer classifies the responses through the protocol; the fake one uses the real
        // Grbl rules so what counts as an acknowledgement is the same here as on the wire.
        _controller.ClassifyResponse(Arg.Any<string>())
                   .Returns(ci => GrblResponseClassifier.Classify(ci.Arg<string>()));

        _controller.When(g => g.SendLineAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()))
             .Do(ci =>
             {
                 string line = ci.ArgAt<string>(0);
                 _sent.Add(line);
                 foreach (string response in _responder(line))
                     _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, response);
             });

        _file = Path.Combine(Path.GetTempPath(), $"job-{Guid.NewGuid():N}.nc");
    }

    private async Task<JobRunner> LoadedRunnerAsync(params string[] lines)
    {
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller))
        {
            SendLineNumbers = false,
        };
        await File.WriteAllLinesAsync(_file, lines);
        await runner.LoadFileAsync(_file);
        return runner;
    }

    [Fact]
    public async Task LoadFileAsync_ResetsProgressAndState()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0");

        runner.State.Should().Be(JobState.Idle);
        runner.CurrentLine.Should().Be(0);
    }

    [Fact]
    public async Task StartAsync_SendsEveryLineInOrder_AndCompletes()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0", "G1 X10");
        var states = new List<JobState>();
        var completed = new List<int>();
        runner.StateChanged += (_, s) => states.Add(s);
        runner.LineCompleted += (_, n) => completed.Add(n);

        await runner.StartAsync();

        _sent.Should().Equal("G21", "G0 X0", "G1 X10");
        completed.Should().Equal(1, 2, 3);
        runner.CurrentLine.Should().Be(3);
        runner.State.Should().Be(JobState.Completed);
        states.Should().ContainInOrder(JobState.Running, JobState.Completed);
    }

    [Fact]
    public async Task StartAsync_FromLine_SkipsEarlierLines()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0", "G1 X10");

        await runner.StartAsync(2);

        _sent.Should().Equal("G0 X0", "G1 X10");
        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task StartAsync_StopsAtFirstError_AndReportsError()
    {
        var runner = await LoadedRunnerAsync("G21", "G99", "G0 X0");
        _responder = line => line == "G99" ? new[] { "error:20" } : new[] { "ok" };

        await runner.StartAsync();

        _sent.Should().Equal("G21", "G99");
        runner.State.Should().Be(JobState.Error);
    }

    [Fact]
    public async Task StartAsync_StopsAtAlarm()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 Z-100");
        _responder = line => line == "G0 Z-100" ? new[] { "ALARM:2" } : new[] { "ok" };

        await runner.StartAsync();

        runner.State.Should().Be(JobState.Error);
    }

    [Fact]
    public async Task StartAsync_IgnoresLinesThatAreNotAcknowledgements()
    {
        // "[MSG:...]" must not be mistaken for an acknowledgement, otherwise the
        // stream would advance one line too early.
        var runner = await LoadedRunnerAsync("G21", "G0 X0");
        _responder = _ => new[] { "[MSG:Probe connected]", "[GC:G0 G54]", "ok" };

        await runner.StartAsync();

        _sent.Should().Equal("G21", "G0 X0");
        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task StartAsync_OnEmptyProgram_CompletesWithoutSending()
    {
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller))
        {
            SendLineNumbers = false,
        };
        await File.WriteAllLinesAsync(_file, Array.Empty<string>());
        await runner.LoadFileAsync(_file);

        await runner.StartAsync();

        _sent.Should().BeEmpty();
        runner.State.Should().Be(JobState.Completed);
    }

    /// <summary>
    /// Blank lines are ordinary program lines, but the protocol never transmits them, so no
    /// acknowledgement follows. Waiting for one failed the job at the first blank line — the app
    /// stopped at line 7 of test_gcode.nc (blank) right after "G0 Z10" when run against the
    /// simulator: 6 of 126 lines streamed, then the job died.
    /// </summary>
    [Fact]
    public async Task StartAsync_BlankLines_DoNotStallTheJob()
    {
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromMilliseconds(60))) { SendLineNumbers = false };
        await File.WriteAllLinesAsync(_file, ["G21", "", "G0 Z10", "", "G1 X10"]);
        await runner.LoadFileAsync(_file);

        // A real controller never answers a line that was never transmitted.
        _responder = line => string.IsNullOrEmpty(line) ? Array.Empty<string>() : new[] { "ok" };

        await runner.StartAsync();

        _sent.Should().Equal("G21", "G0 Z10", "G1 X10");
        runner.State.Should().Be(JobState.Completed);
    }

    /// <summary>
    /// A manual tool change parks the job: the controller reports the Tool state and withholds the
    /// acknowledgement of the M6 line until the operator confirms the change, and only then does
    /// the program continue. Without this the job sat on the M6 line until the acknowledgement
    /// timeout fired and then failed — with nothing telling the operator why.
    /// </summary>
    [Fact]
    public async Task ManualToolChange_ParksTheJob_AndResumesAfterTheOperatorAcknowledges()
    {
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromMilliseconds(60))) { SendLineNumbers = false };
        await File.WriteAllLinesAsync(_file, ["G21", "T1 M6", "G0 X10"]);
        await runner.LoadFileAsync(_file);

        // The controller does not answer the M6 line until the change is acknowledged.
        _responder = line => line.Contains("M6") ? Array.Empty<string>() : new[] { "ok" };

        var states = new List<JobState>();
        runner.StateChanged += (_, s) => states.Add(s);

        Task run = runner.StartAsync();

        // What the status reports carry while the change is pending.
        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            _controller, new ControllerState { State = ControllerStatus.Tool });

        runner.State.Should().Be(JobState.AwaitingToolChange);
        states.Should().Contain(JobState.AwaitingToolChange);
        _sent.Should().Equal("G21", "T1 M6");

        // The operator changed the tool and pressed cycle start. ResumeAsync waits for the run to
        // finish, so the acknowledgement it triggers is released from here.
        Task resuming = runner.ResumeAsync();

        await _controller.Received(1).ToolAckAsync(Arg.Any<CancellationToken>());

        // The acknowledgement alone does not release the parked line: grblHAL switches to a
        // secondary input buffer and only a cycle start brings the program back
        // (agent/specs/grbl-protocol.md §8).
        await _controller.Received(1).CycleStartAsync(Arg.Any<CancellationToken>());
        runner.State.Should().Be(JobState.Running);

        // The controller answers the parked line and the program finishes.
        _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, "ok");
        await resuming;
        await run;

        _sent.Should().Equal("G21", "T1 M6", "G0 X10");
        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task StopAsync_WhileAwaitingToolChange_AbortsTheJob()
    {
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromMilliseconds(60))) { SendLineNumbers = false };
        await File.WriteAllLinesAsync(_file, ["G21", "T1 M6", "G0 X10"]);
        await runner.LoadFileAsync(_file);
        _responder = line => line.Contains("M6") ? Array.Empty<string>() : new[] { "ok" };

        Task run = runner.StartAsync();
        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            _controller, new ControllerState { State = ControllerStatus.Tool });
        runner.State.Should().Be(JobState.AwaitingToolChange);

        await runner.StopAsync();

        await _controller.Received(1).SoftResetAsync(Arg.Any<CancellationToken>());
        runner.State.Should().Be(JobState.Idle);
        await run;
    }

    [Fact]
    public async Task StatusReport_OtherStates_DoNotChangeTheJobState()
    {
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromMilliseconds(60))) { SendLineNumbers = false };
        await File.WriteAllLinesAsync(_file, ["G21", "G0 X10"]);
        await runner.LoadFileAsync(_file);

        _responder = line => line == "G0 X10" ? Array.Empty<string>() : new[] { "ok" };
        Task run = runner.StartAsync();

        foreach (ControllerStatus state in new[] { ControllerStatus.Run, ControllerStatus.Idle })
        {
            _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
                _controller, new ControllerState { State = state });
        }

        runner.State.Should().Be(JobState.Running,
            "a controller that reports running or idle says nothing about the job");

        _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, "ok");
        await run;
        runner.State.Should().Be(JobState.Completed);
    }

    [Theory]
    [InlineData(ControllerStatus.Hold)]
    [InlineData(ControllerStatus.Door)]
    public async Task AControllerSideHold_ShowsUpAsAPausedJob(ControllerStatus state)
    {
        // The operator hit feed hold on the machine itself, or opened the safety door - not the
        // app's Pause. The controller stops and withholds acknowledgements until a cycle start, so
        // a job that kept saying "running" described neither the machine nor what the app was
        // waiting for, and it would only give up after the acknowledgement timeout.
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromMilliseconds(60))) { SendLineNumbers = false };
        await File.WriteAllLinesAsync(_file, ["G21", "G0 X10"]);
        await runner.LoadFileAsync(_file);
        _responder = _ => Array.Empty<string>();   // the controller is holding the line

        Task run = runner.StartAsync();
        _sent.Should().Equal("G21");

        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            _controller, new ControllerState { State = state });

        runner.State.Should().Be(JobState.Paused);

        // Cycle start resumes it: the controller answers the line it was holding.
        _responder = _ => new[] { "ok" };
        _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, "ok");
        await runner.ResumeAsync();
        await run;

        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task AnAckThatWaitsBehindThePlannerQueue_DoesNotFailTheRun()
    {
        // "ok" means the controller took the line into its planner, not that the motion is done, so a
        // program small enough to be buffered whole is acknowledged line by line in a moment and its
        // last line only when the machine reaches it. On the real machine a 47-line air run was
        // buffered into a 100-block planner at once and its final M30 was answered 95 s later — the
        // 30 s acknowledgement timeout then failed a run that had gone perfectly (2026-11-14).
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromMilliseconds(60))) { SendLineNumbers = false };
        await File.WriteAllLinesAsync(_file, ["G21", "G0 X10"]);
        await runner.LoadFileAsync(_file);
        _responder = _ => Array.Empty<string>();   // the whole program sits in the queue, unanswered

        Task run = runner.StartAsync();
        _sent.Should().Equal("G21");

        // What the machine reports while it works through the queue.
        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            _controller, new ControllerState { State = ControllerStatus.Run });

        // Several acknowledgement timeouts pass with the line still in the queue.
        await Task.Delay(250);

        runner.State.Should().Be(JobState.Running,
            "a line behind the planner queue is not a link that stopped answering");

        // The machine reaches the lines and answers them.
        _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, "ok");
        for (int i = 0; i < 50 && _sent.Count < 2; i++)
            await Task.Delay(20);

        _sent.Should().Equal("G21", "G0 X10");
        _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, "ok");

        await run.WaitAsync(TimeSpan.FromSeconds(2));
        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task AControllerSideAlarm_EndsTheJob()
    {
        // The app can miss the ALARM: line - reconnecting into an alarm, say - so the state report
        // has to say the same thing: nothing will be acknowledged again.
        var runner = await LoadedRunnerAsync("G21", "G0 X10");
        int answered = 0;
        _responder = _ => answered++ == 0 ? Array.Empty<string>() : new[] { "ok" };

        Task run = runner.StartAsync();

        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            _controller, new ControllerState { State = ControllerStatus.Alarm });

        await run.WaitAsync(TimeSpan.FromSeconds(2));

        runner.State.Should().Be(JobState.Error);
    }

    [Fact]
    public async Task PauseAsync_SendsFeedHold_AndResumeDoesNotStartASecondLoop()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0", "G1 X10");

        // Withhold the acknowledgement of the first line so the loop parks while
        // waiting for it, which is exactly the state a feed hold has to handle.
        int answered = 0;
        _responder = _ => answered++ == 0 ? Array.Empty<string>() : new[] { "ok" };

        var run = runner.StartAsync();
        await runner.PauseAsync();

        runner.State.Should().Be(JobState.Paused);
        await _controller.Received(1).FeedHoldAsync(Arg.Any<CancellationToken>());
        _sent.Should().Equal("G21");

        // Release the acknowledgement, then cycle-start.
        _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, "ok");
        await runner.ResumeAsync();
        await run;

        await _controller.Received(1).CycleStartAsync(Arg.Any<CancellationToken>());
        _sent.Should().Equal("G21", "G0 X0", "G1 X10");
        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task StopAsync_SendsSoftReset_AndReturnsToIdle()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0", "G1 X10");

        // Withhold the first acknowledgement so the loop is mid-send when stopped.
        int answered = 0;
        _responder = _ => answered++ == 0 ? Array.Empty<string>() : new[] { "ok" };

        var run = runner.StartAsync();
        await runner.StopAsync();

        await _controller.Received(1).SoftResetAsync(Arg.Any<CancellationToken>());
        runner.State.Should().Be(JobState.Idle);
        runner.CurrentLine.Should().Be(0);

        await run;
    }

    [Fact]
    public async Task StopAsync_WhileMoving_DeceleratesWithFeedHoldBeforeSoftReset()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X100");
        _responder = _ => Array.Empty<string>();

        Task run = runner.StartAsync();
        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            _controller, new ControllerState { State = ControllerStatus.Run });

        Task stop = runner.StopAsync();

        await _controller.Received(1).FeedHoldAsync(Arg.Any<CancellationToken>());
        await _controller.DidNotReceive().SoftResetAsync(Arg.Any<CancellationToken>());

        // Still decelerating (Hold:1) — must not soft-reset yet.
        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            _controller, new ControllerState { State = ControllerStatus.Hold, Substate = 1 });
        await Task.Delay(20);
        await _controller.DidNotReceive().SoftResetAsync(Arg.Any<CancellationToken>());

        // Fully stopped (Hold:0) — now soft-resetting to Idle is safe.
        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(
            _controller, new ControllerState { State = ControllerStatus.Hold, Substate = 0 });

        await stop;
        await run;

        await _controller.Received(1).SoftResetAsync(Arg.Any<CancellationToken>());
        runner.State.Should().Be(JobState.Idle);
    }

    [Fact]
    public async Task Stop_AfterCompletion_AllowsRunningAgain()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0");

        await runner.StartAsync();
        runner.State.Should().Be(JobState.Completed);

        await runner.StopAsync();
        runner.State.Should().Be(JobState.Idle);

        _sent.Clear();
        await runner.StartAsync();

        _sent.Should().Equal("G21", "G0 X0");
        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task AnAlarmFromTheController_EndsTheJobInsteadOfWaitingForAnAck()
    {
        // The controller alarmed: it will not acknowledge the line it is holding, and no further
        // line will run. The job used to sit on that line for the whole acknowledgement timeout
        // (30 s) with the UI showing it as still running, and only then report an error.
        var runner = await LoadedRunnerAsync("G21", "G0 X0", "G1 X10");

        int answered = 0;
        _responder = _ => answered++ == 0 ? Array.Empty<string>() : new[] { "ok" };

        Task run = runner.StartAsync();

        _sent.Should().Equal("G21");

        _controller.AlarmReceived += Raise.Event<EventHandler<int>>(_controller, 1);

        await run.WaitAsync(TimeSpan.FromSeconds(2));

        runner.State.Should().Be(JobState.Error);
        _sent.Should().Equal(new[] { "G21" }, "the line after an alarm must never be sent");
    }

    [Fact]
    public async Task AnAlarmWhileTheJobIsIdle_DoesNotChangeItsState()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0");
        var states = new List<JobState>();
        runner.StateChanged += (_, s) => states.Add(s);

        _controller.AlarmReceived += Raise.Event<EventHandler<int>>(_controller, 1);

        runner.State.Should().Be(JobState.Idle);
        states.Should().BeEmpty();
    }

    [Fact]
    public async Task Breakpoint_BeforeSend_PausesSenderWithoutImmediateFeedHold()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0", "G1 X10");
        runner.SetBreakpoint(2, true);

        Task run = runner.StartAsync();

        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (runner.State != JobState.Paused && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        runner.State.Should().Be(JobState.Paused);
        _sent.Should().Equal("G21");
        await _controller.DidNotReceive().FeedHoldAsync(Arg.Any<CancellationToken>());

        await runner.ResumeAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(2));

        _sent.Should().Equal("G21", "G0 X0", "G1 X10");
        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task DynamicBreakpoint_ForAlreadyBufferedLine_SendsFeedHoldWhenExecutingLineReachesIt()
    {
        var runner = await LoadedRunnerAsync("G21", "G0 X0", "G1 X10", "G1 X20");

        int answered = 0;
        _responder = _ => answered++ < 3 ? new[] { "ok" } : Array.Empty<string>();

        Task run = runner.StartAsync();

        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (_sent.Count < 4 && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        runner.State.Should().Be(JobState.Running);
        runner.SetBreakpoint(2, true);
        runner.NotifyExecutingLine(2);

        deadline = DateTime.UtcNow.AddSeconds(2);
        while (runner.State != JobState.Paused && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        runner.State.Should().Be(JobState.Paused);
        await _controller.Received(1).FeedHoldAsync(Arg.Any<CancellationToken>());

        _controller.ResponseReceived += Raise.Event<EventHandler<string>>(_controller, "ok");
        await runner.ResumeAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(2));
        runner.State.Should().Be(JobState.Completed);
    }

    [Fact]
    public async Task StartAsync_PrefixesLineNumbersByDefault()
    {
        var runner = new JobRunner(_controller, new GCodeStreamer(_controller));
        await File.WriteAllLinesAsync(_file, new[] { "(comment)", "G21", "G0 X0", "N10 G1 X5" });
        await runner.LoadFileAsync(_file);

        await runner.StartAsync();

        _sent.Should().Equal("(comment)", "N2 G21", "N3 G0 X0", "N10 G1 X5");
        runner.State.Should().Be(JobState.Completed);
    }
}
