using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.IntegrationTests.Mocks;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Services;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// E2E tests for JobViewModel: file lifecycle, state transitions, progress.
/// </summary>
public class JobViewModelTests : IDisposable
{
    private readonly ServiceProvider _services;
    private readonly MockCommunicationStream _mockStream;

    public JobViewModelTests()
    {
        _mockStream = new MockCommunicationStream();

        _services = new ServiceCollection()
            .AddSingleton<ICommunicationStream>(_mockStream)
            .AddSingleton<IControllerProtocol, GrblProtocol>()
            .AddSingleton<IControllerSettings>(provider => provider.GetRequiredService<IControllerProtocol>())
            .AddSingleton<IMachineState, MachineState>()
            .AddSingleton<GCodeStreamer>()
            .AddTransient<IJobRunner, JobRunner>()
            .AddSingleton<ICommunicationService>(ConnectedLink())
            .AddTransient<JobViewModel>()
            .BuildServiceProvider();
    }

    /// <summary>
    /// A link that is open. Cycle start and feed hold only mean something at the controller, so they
    /// are dead without one — every test here but the gate's own needs the link live.
    /// </summary>
    private static ICommunicationService ConnectedLink()
    {
        var stream = Substitute.For<ICommunicationStream>();
        stream.IsOpen.Returns(true);

        var comms = Substitute.For<ICommunicationService>();
        comms.ActiveStream.Returns(stream);
        return comms;
    }

    /// <summary>
    /// With no link the bar's two controller controls read dead instead of silently doing nothing —
    /// pressing cycle start would send a byte nobody receives. A link that comes up makes them live,
    /// and losing the link takes them away again.
    /// </summary>
    [Fact]
    public void JobViewModel_ControllerControls_FollowTheLink()
    {
        var disconnected = new JobViewModel(
            Substitute.For<IJobRunner>(), Substitute.For<IControllerProtocol>());

        disconnected.CanCycleStart.Should().BeFalse("with no link there is nothing to start or resume");
        disconnected.CanFeedHold.Should().BeFalse("a feed hold could not reach the controller");

        var comms = ConnectedLink();
        var connected = new JobViewModel(
            Substitute.For<IJobRunner>(), Substitute.For<IControllerProtocol>(), comms);

        connected.CanCycleStart.Should().BeTrue("an open link leaves cycle start available");
        connected.CanFeedHold.Should().BeTrue();

        comms.Disconnected += Raise.Event<EventHandler>(comms, EventArgs.Empty);

        connected.CanCycleStart.Should().BeFalse("the link went down, so the control goes with it");
        connected.CanFeedHold.Should().BeFalse();
    }

    [Fact]
    public void JobViewModel_InitialState_Idle()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        vm.State.Should().Be(JobState.Idle);
        vm.FileName.Should().BeEmpty();
        vm.CanStart.Should().BeFalse();
        vm.CanStop.Should().BeFalse();
    }

    /// <summary>
    /// The cycle-start button starts a run and resumes one the controller is holding. Gating it on
    /// <c>CanStart</c> alone left it disabled while the job was held, so the program stood still and
    /// the operator had no way to continue it from the main control.
    /// </summary>
    [Fact]
    public void JobViewModel_CanCycleStart_CoversStartingAndResuming()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        vm.FilePath = "program.nc";

        vm.State = JobState.Idle;
        vm.CanCycleStart.Should().BeTrue("a loaded program can be started");

        vm.State = JobState.Paused;
        vm.CanCycleStart.Should().BeTrue("a held job is resumed with the same button");

        vm.State = JobState.AwaitingToolChange;
        vm.CanCycleStart.Should().BeTrue("cycle start is what confirms a manual tool change");

        vm.State = JobState.Running;
        vm.CanCycleStart.Should().BeFalse("a running job has nothing to start or resume");

        vm.FilePath = string.Empty;
        vm.State = JobState.Idle;
        vm.CanCycleStart.Should().BeTrue(
            "with nothing loaded the controller can still be holding a run of its own (the safety " +
            "door, a physical hold switch, another sender) — cycle start is how it is released");
    }

    /// <summary>
    /// With nothing loaded here the bar's cycle-start button is not a dead control: it cycle-starts the
    /// controller, which is what the MDI panel's duplicate button used to do (it is gone now).
    /// </summary>
    [Fact]
    public async Task JobViewModel_CycleStart_WithNothingLoaded_CycleStartsTheController()
    {
        var vm = _services.GetRequiredService<JobViewModel>();

        await vm.StartJobCommand.ExecuteAsync(null);

        _mockStream.SentCommands.Should().Contain("0x81", "CMD_CYCLE_START = 0x81");
    }

    /// <summary>
    /// Feed hold is the controller's hold as well as the job's: with no job running it still reaches
    /// the machine (a jog, or a run another sender started).
    /// </summary>
    [Fact]
    public async Task JobViewModel_FeedHold_WithNoJobRunning_HoldsTheController()
    {
        var vm = _services.GetRequiredService<JobViewModel>();

        await vm.PauseJobCommand.ExecuteAsync(null);

        _mockStream.SentCommands.Should().Contain("0x82", "CMD_FEED_HOLD = 0x82");
    }

    [Fact]
    public void JobViewModel_UnloadedFile_CanLoadIsTrue()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        vm.CanLoad.Should().BeTrue();
    }

    [Fact]
    public void JobViewModel_FileName_IsSetAfterLoad()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        // Simulate setting file info directly
        typeof(JobViewModel).GetProperty("FileName")!.SetValue(vm, "test.nc");
        typeof(JobViewModel).GetProperty("FilePath")!.SetValue(vm, "/path/test.nc");

        vm.FileName.Should().Be("test.nc");
    }

    [Fact]
    public void JobViewModel_ProgressPercent_CalculatesCorrectly()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        typeof(JobViewModel).GetProperty("TotalLines")!.SetValue(vm, 1000);
        typeof(JobViewModel).GetProperty("CurrentLine")!.SetValue(vm, 500);

        vm.ProgressPercent.Should().Be(50.0);
    }

    /// <summary>
    /// Loading a file must make the total line count real. Nothing used to assign
    /// <c>TotalLines</c>, so progress stayed at 0% (and the readout showed "/0") even
    /// though the file had loaded — the debug auto-connect logged "0 lines" for a
    /// 126-line fixture.
    /// </summary>
    [Fact]
    public async Task JobViewModel_LoadFile_SetsTotalLines_FromTheRunner()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-job-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "G0 X0 Y0", "G1 Z-1 F100", "M2"]);

        try
        {
            await vm.LoadFileCommand.ExecuteAsync(path);

            vm.TotalLines.Should().Be(4);
            vm.CurrentLine.Should().Be(0);
            vm.ProgressPercent.Should().Be(0.0);
            vm.FileName.Should().Be(Path.GetFileName(path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// Loading a file must re-evaluate <see cref="JobViewModel.CanStart"/>. The job panel binds
    /// the "▶ 사이클 시작" button's IsEnabled to it, and a binding only re-reads its source when
    /// the property raises PropertyChanged: <c>FilePath</c> is assigned during the load, and the
    /// runner stays in <c>Idle</c> (so the State setter raised nothing either). Without the
    /// notification the button stayed greyed out after a program was loaded, so a job could not
    /// be started from the job panel at all.
    /// </summary>
    [Fact]
    public async Task JobViewModel_LoadFile_NotifiesCanStart()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        var changed = new List<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not null)
                changed.Add(e.PropertyName);
        };

        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-canstart-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "M2"]);

        try
        {
            await vm.LoadFileCommand.ExecuteAsync(path);

            vm.CanStart.Should().BeTrue("a loaded program can be started");
            changed.Should().Contain(nameof(JobViewModel.CanStart),
                "the start button's IsEnabled binding only updates on this notification");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task JobViewModel_UnloadFile_NotifiesCanStart()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-canstart-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "M2"]);

        try
        {
            await vm.LoadFileCommand.ExecuteAsync(path);

            var changed = new List<string>();
            vm.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is not null)
                    changed.Add(e.PropertyName);
            };

            vm.UnloadFileCommand.Execute(null);

            vm.CanStart.Should().BeFalse();
            changed.Should().Contain(nameof(JobViewModel.CanStart),
                "unloading must disable the start button again");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void JobViewModel_UnloadFile_ClearsTotalLines()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        typeof(JobViewModel).GetProperty("TotalLines")!.SetValue(vm, 42);

        vm.UnloadFileCommand.Execute(null);

        vm.TotalLines.Should().Be(0);
        vm.CurrentLine.Should().Be(0);
        vm.FileName.Should().BeEmpty();
    }

    [Fact]
    public async Task JobViewModel_ResetCommand_RewindsProgressAndElapsedTime()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        typeof(JobViewModel).GetProperty("TotalLines")!.SetValue(vm, 100);
        typeof(JobViewModel).GetProperty("CurrentLine")!.SetValue(vm, 40);

        await vm.ResetCommand.ExecuteAsync(null);

        vm.CurrentLine.Should().Be(0);
        vm.ElapsedTime.Should().Be(TimeSpan.Zero);
        vm.ProgressPercent.Should().Be(0.0);
    }

    [Fact]
    public async Task JobViewModel_ResetCommand_KeepsFileLoaded()
    {
        var vm = _services.GetRequiredService<JobViewModel>();
        typeof(JobViewModel).GetProperty("FileName")!.SetValue(vm, "part.nc");
        typeof(JobViewModel).GetProperty("FilePath")!.SetValue(vm, "/tmp/part.nc");

        await vm.ResetCommand.ExecuteAsync(null);

        vm.FileName.Should().Be("part.nc");
        vm.State.Should().Be(JobState.Idle);
    }

    /// <summary>
    /// A manual tool change must not be a dead end: cycle start is what acknowledges it to the
    /// controller, and the operator has to be able to abort it. Both buttons used to be disabled in
    /// that state, so the job could not be continued or stopped from the panel.
    /// </summary>
    [Fact]
    public async Task JobViewModel_AwaitingToolChange_KeepsCycleStartAndStopUsable()
    {
        var runner = Substitute.For<IJobRunner>();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>());
        await vm.LoadFileCommand.ExecuteAsync("/tmp/part.nc");

        runner.StateChanged +=
            Raise.Event<EventHandler<JobState>>(runner, JobState.AwaitingToolChange);

        vm.IsAwaitingToolChange.Should().BeTrue();
        vm.CanStart.Should().BeTrue("cycle start is what acknowledges the tool change");
        vm.CanStop.Should().BeTrue("the operator must be able to abort a tool change");
        vm.State.Should().Be(JobState.AwaitingToolChange, "nothing is moving");
        vm.IsNotRunning.Should().BeFalse("the job is still in flight");
        vm.CanLoad.Should().BeFalse("the program cannot be swapped mid-job");
    }

    /// <summary>
    /// Cycle start while the controller waits for a tool change resumes the program (and
    /// acknowledges the change) instead of restarting it from the first line.
    /// </summary>
    [Fact]
    public async Task JobViewModel_CycleStart_WhileAwaitingToolChange_Resumes()
    {
        var runner = Substitute.For<IJobRunner>();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>());
        await vm.LoadFileCommand.ExecuteAsync("/tmp/part.nc");
        runner.StateChanged +=
            Raise.Event<EventHandler<JobState>>(runner, JobState.AwaitingToolChange);

        await vm.StartJobCommand.ExecuteAsync(null);

        await runner.Received(1).ResumeAsync(Arg.Any<CancellationToken>());
        await runner.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// Cycle start must stay usable while the run it started is parked on a tool change — that
    /// button is what acknowledges the change. An async command that awaits the whole run disables
    /// itself while it executes, so the button went grey at exactly the moment it was needed and
    /// the parked job could not be continued from the panel at all.
    /// </summary>
    [Fact]
    public async Task JobViewModel_CycleStart_StaysUsable_WhileTheRunIsParked()
    {
        var runner = Substitute.For<IJobRunner>();
        var parkedRun = new TaskCompletionSource();
        runner.StartAsync(Arg.Any<CancellationToken>()).Returns(parkedRun.Task);

        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), ConnectedLink());
        await vm.LoadFileCommand.ExecuteAsync("/tmp/part.nc");

        // The run neither completes nor fails (it is parked), so the command stays in flight.
        Task executing = vm.StartJobCommand.ExecuteAsync(null);

        vm.StartJobCommand.CanExecute(null).Should().BeTrue(
            "the operator acknowledges a tool change with this button");

        parkedRun.SetResult();
        await executing;
    }

    /// <summary>
    /// Pressing cycle start a second time (which is how a manual tool change is acknowledged, and
    /// how a feed hold is released) must not cancel the run the first press started. The command's
    /// per-invocation token used to be handed to the runner, and a cancelable async command cancels
    /// its previous execution — so the resume aborted the job it was meant to continue, leaving it
    /// parked on the M6 line forever.
    /// </summary>
    [Fact]
    public async Task JobViewModel_CycleStart_DoesNotCancelTheRunItStarted()
    {
        var runner = Substitute.For<IJobRunner>();
        var parkedRun = new TaskCompletionSource();
        CancellationToken runToken = default;
        runner.StartAsync(Arg.Do<CancellationToken>(token => runToken = token))
              .Returns(parkedRun.Task);

        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>());
        await vm.LoadFileCommand.ExecuteAsync("/tmp/part.nc");

        Task first = vm.StartJobCommand.ExecuteAsync(null);

        // Cycle start again, while the first run is parked on a tool change.
        runner.StateChanged +=
            Raise.Event<EventHandler<JobState>>(runner, JobState.AwaitingToolChange);
        Task second = vm.StartJobCommand.ExecuteAsync(null);
        await runner.Received(1).ResumeAsync(Arg.Any<CancellationToken>());

        runToken.IsCancellationRequested.Should().BeFalse(
            "the parked run must survive the cycle start that acknowledges the tool change");

        parkedRun.SetResult();
        await first;
        await second;
    }

    /// <summary>
    /// A manual tool change parks the machine until the operator acts, and the status line alone was
    /// easy to miss: the job raises a modal dialog naming the tool the parked block asks for, and
    /// both of its answers go through the same commands the panel's own buttons use.
    /// </summary>
    [Fact]
    public async Task JobViewModel_AwaitingToolChange_AsksWithAModalDialog()
    {
        var runner = Substitute.For<IJobRunner>();
        var windows = Substitute.For<IWindowService>();
        var prompt = new ToolChangePromptViewModel();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(),
            windowService: windows, toolChangePrompt: prompt);

        // The runner is holding the third line (index 2) and waiting for its acknowledgement.
        runner.Lines.Returns(new List<string> { "G21", "G0 X0 Y0", "T2 M6", "G0 X5", "M2" });
        runner.CurrentLine.Returns(2);
        runner.FileChanged += Raise.Event<EventHandler>(runner, EventArgs.Empty);

        runner.StateChanged += Raise.Event<EventHandler<JobState>>(runner, JobState.AwaitingToolChange);

        await windows.Received(1).ShowDialogAsync(prompt);
        prompt.ToolNumber.Should().Be(2, "the dialog names the tool the parked block asks for");

        // "계속" is the cycle start the controller is waiting for.
        prompt.ContinueCommand.Execute(null);

        await runner.Received(1).ResumeAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JobViewModel_ToolChangeDialog_CanAbortTheJob()
    {
        var runner = Substitute.For<IJobRunner>();
        var prompt = new ToolChangePromptViewModel();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), toolChangePrompt: prompt);
        await vm.LoadFileCommand.ExecuteAsync("/tmp/part.nc");
        runner.StateChanged += Raise.Event<EventHandler<JobState>>(runner, JobState.AwaitingToolChange);

        prompt.AbortCommand.Execute(null);

        await runner.Received(1).StopAsync(Arg.Any<CancellationToken>());
        await runner.DidNotReceive().ResumeAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// The dialog is raised once per park: the controller keeps reporting the Tool state, and every
    /// report sets the same job state — a second dialog for each of them would be unusable.
    /// </summary>
    [Fact]
    public async Task JobViewModel_AwaitingToolChange_AsksOnce()
    {
        var runner = Substitute.For<IJobRunner>();
        var windows = Substitute.For<IWindowService>();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), windowService: windows);
        await vm.LoadFileCommand.ExecuteAsync("/tmp/part.nc");

        for (int i = 0; i < 3; i++)
            runner.StateChanged += Raise.Event<EventHandler<JobState>>(runner, JobState.AwaitingToolChange);

        await windows.Received(1).ShowDialogAsync(Arg.Any<object>());
    }

    [Fact]
    public async Task JobViewModel_LoadFile_WithoutPath_OpensDialogAndLoadsSelectedFile()
    {
        var runner = Substitute.For<IJobRunner>();
        var files = Substitute.For<IFileDialogService>();
        files.OpenFile(Arg.Any<string>(), Arg.Any<string>()).Returns(@"C:\gcode\part.nc");
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), fileDialogs: files);

        await vm.LoadFileCommand.ExecuteAsync(null);

        files.Received(1).OpenFile(Arg.Any<string>(), Arg.Any<string>());
        await runner.Received(1).LoadFileAsync(@"C:\gcode\part.nc", Arg.Any<CancellationToken>());
        vm.FilePath.Should().Be(@"C:\gcode\part.nc");
        vm.FileName.Should().Be("part.nc");
    }

    [Fact]
    public async Task JobViewModel_LoadFile_WithoutPath_DoesNothingWhenDialogCancelled()
    {
        var runner = Substitute.For<IJobRunner>();
        var files = Substitute.For<IFileDialogService>();
        files.OpenFile(Arg.Any<string>(), Arg.Any<string>()).Returns((string?)null);
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), fileDialogs: files);

        await vm.LoadFileCommand.ExecuteAsync(null);

        files.Received(1).OpenFile(Arg.Any<string>(), Arg.Any<string>());
        await runner.DidNotReceive().LoadFileAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        vm.FilePath.Should().BeEmpty();
        vm.FileName.Should().BeEmpty();
    }

    [Fact]
    public async Task JobViewModel_LoadFile_WithPath_SkipsDialog()
    {
        var runner = Substitute.For<IJobRunner>();
        var files = Substitute.For<IFileDialogService>();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), fileDialogs: files);

        await vm.LoadFileCommand.ExecuteAsync("/tmp/part.nc");

        files.DidNotReceive().OpenFile(Arg.Any<string>(), Arg.Any<string>());
        await runner.Received(1).LoadFileAsync("/tmp/part.nc", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void JobViewModel_SeekToLine_UpdatesCurrentLineAndRaisesSeekRequested_WhenIdle()
    {
        var runner = Substitute.For<IJobRunner>();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), ConnectedLink())
        {
            FilePath = "part.nc",
            TotalLines = 100
        };

        int? requested = null;
        vm.SeekRequested += (_, line) => requested = line;

        vm.CanSeek.Should().BeTrue();
        vm.SeekLine = 42;

        vm.CurrentLine.Should().Be(42);
        vm.ProgressPercent.Should().BeApproximately(42.0, 0.01);
        requested.Should().Be(42);

        // Moving to 0 scrolls NC view to line 1 without clamping CurrentLine away from 0.
        vm.SeekLine = 0;
        vm.CurrentLine.Should().Be(0);
        requested.Should().Be(1);
    }

    [Fact]
    public void JobViewModel_SeekToLine_IgnoredWhileRunning()
    {
        var runner = Substitute.For<IJobRunner>();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), ConnectedLink())
        {
            FilePath = "part.nc",
            TotalLines = 100,
            CurrentLine = 10,
            State = JobState.Running
        };

        int? requested = null;
        vm.SeekRequested += (_, line) => requested = line;

        vm.CanSeek.Should().BeFalse();
        vm.SeekLine = 80;

        vm.CurrentLine.Should().Be(10);
        requested.Should().BeNull();
    }

    [Fact]
    public void JobViewModel_SyncLineFromEditor_UpdatesSliderWithoutRaisingSeekRequested()
    {
        var runner = Substitute.For<IJobRunner>();
        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), ConnectedLink())
        {
            FilePath = "part.nc",
            TotalLines = 100
        };

        bool seekRaised = false;
        vm.SeekRequested += (_, _) => seekRaised = true;

        vm.SyncLineFromEditor(55);

        vm.CurrentLine.Should().Be(55);
        vm.SeekLine.Should().Be(55);
        seekRaised.Should().BeFalse();
    }

    [Fact]
    public async Task JobViewModel_StartJob_FromSeekedLine_AsksConfirmationAndStartsThere()
    {
        var runner = Substitute.For<IJobRunner>();
        var messageBox = Substitute.For<IMessageBoxService>();
        messageBox.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(true);

        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), ConnectedLink(), messageBox: messageBox)
        {
            FilePath = "part.nc",
            TotalLines = 100
        };
        vm.SeekToLine(25);

        await vm.StartJobCommand.ExecuteAsync(null);

        await messageBox.Received(1).ConfirmAsync(Arg.Any<string>(), Arg.Any<string>());
        await runner.Received(1).StartAsync(25, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task JobViewModel_StartJob_FromSeekedLine_Declined_DoesNotStart()
    {
        var runner = Substitute.For<IJobRunner>();
        var messageBox = Substitute.For<IMessageBoxService>();
        messageBox.ConfirmAsync(Arg.Any<string>(), Arg.Any<string>()).Returns(false);

        var vm = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), ConnectedLink(), messageBox: messageBox)
        {
            FilePath = "part.nc",
            TotalLines = 100
        };
        vm.SeekToLine(25);

        await vm.StartJobCommand.ExecuteAsync(null);

        await messageBox.Received(1).ConfirmAsync(Arg.Any<string>(), Arg.Any<string>());
        await runner.DidNotReceive().StartAsync(Arg.Any<int>(), Arg.Any<CancellationToken>());
        await runner.DidNotReceive().StartAsync(Arg.Any<CancellationToken>());
    }

    public void Dispose()
    {
        _services.Dispose();
    }
}
