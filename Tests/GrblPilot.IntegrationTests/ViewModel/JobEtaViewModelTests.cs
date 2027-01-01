using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode.Parsing;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;
using Microsoft.Extensions.DependencyInjection;

using GrblPilot.UI.Features.Job;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The job's run-time read-out: the estimate that appears when a program is loaded, and the prediction
/// that follows the run.
/// </summary>
/// <remarks>
/// The arithmetic belongs to Core (<c>JobEtaTests</c>, <c>ProgramTimeEstimatorTests</c>). What is pinned
/// here is the wiring — which event feeds it, what it shows before it can predict anything, what survives a
/// rewind, and that the app's own composition resolves it at all (a missing registration would leave the
/// feature silently dead, which is exactly the kind of failure this project has been bitten by).
/// </remarks>
public class JobEtaViewModelTests
{
    /// <summary>A read-out wired like the app's: the Core estimator, a fresh parser and emulator per estimate.</summary>
    private static JobEtaViewModel Readout() =>
        new(new ProgramTimeEstimator(
                new GCodeProgramCompiler(() => new GCodeParser(new NGCExpr(Substitute.For<IMachine>()))),
                () => new GCodeEmulator()));

    /// <summary>A job whose program is two sixty-second moves: the numbers can be read off the program.</summary>
    private static (JobViewModel Job, IJobRunner Runner) JobWithTwoMinuteProgram()
    {
        var runner = Substitute.For<IJobRunner>();
        runner.Lines.Returns(new List<string> { "G21", "G1 X60 F60", "G1 X120 F60" });
        runner.TotalLines.Returns(3);
        runner.ProgramName.Returns("part.nc");

        var job = new JobViewModel(runner, Substitute.For<IControllerProtocol>(), eta: Readout());
        runner.FileChanged += Raise.Event<EventHandler>(runner, EventArgs.Empty);

        return (job, runner);
    }

    /// <summary>Starting a run from idle is what the runner reports; the read-out follows the state.</summary>
    private static void Start(IJobRunner runner) =>
        runner.StateChanged += Raise.Event<EventHandler<JobState>>(runner, JobState.Running);

    [Fact]
    public void Load_EstimatesTheProgram()
    {
        var (job, _) = JobWithTwoMinuteProgram();

        WaitFor(() => job.Eta.HasEstimatedTotalTime);

        job.Eta.EstimatedTotalTime.TotalSeconds.Should().BeApproximately(120d, 1e-3,
            "two sixty-second moves at the feed they programmed");
        job.Eta.RemainingText.Should().Contain("00:02:00",
            "the background estimate is shown right after loading, before the job starts");
        job.Eta.HasRemainingTime.Should().BeFalse("nothing has run yet");
        job.Eta.IsPending.Should().BeFalse("no job is in flight, so there is nothing to predict");
    }

    [Fact]
    public void Seek_BeforeStart_UpdatesRemainingTextFromBackgroundEstimate()
    {
        var (job, _) = JobWithTwoMinuteProgram();
        WaitFor(() => job.Eta.HasEstimatedTotalTime);

        job.SeekToLine(2); // after G21 and the first 60s move

        job.Eta.RemainingText.Should().Contain("00:01:00",
            "the pre-calculated estimate adjusts immediately to the chosen start line");
    }

    [Fact]
    public void Overrides_BeforeStart_ScaleRemainingTextImmediately()
    {
        var (job, _) = JobWithTwoMinuteProgram();
        WaitFor(() => job.Eta.HasEstimatedTotalTime);

        job.Eta.SetOverrides(feedOverridePercent: 50, rapidOverridePercent: 100);

        job.Eta.EstimatedTotalTime.TotalSeconds.Should().BeApproximately(240d, 1e-3);
        job.Eta.RemainingText.Should().Contain("00:04:00",
            "50% feed override doubles the cutting time immediately without re-parsing");
    }

    /// <summary>
    /// Half the program's work behind the machine, at the rate the model expected: what is left is the other
    /// half of the model, and the total is the run so far plus it.
    /// </summary>
    [Fact]
    public void Progress_ProducesTheRemainingTime()
    {
        var (job, runner) = JobWithTwoMinuteProgram();
        WaitFor(() => job.Eta.HasEstimatedTotalTime);

        Start(runner);
        job.Eta.IsActive.Should().BeTrue("the state is what makes the read-out mean something");

        job.ElapsedTime = TimeSpan.FromSeconds(30);
        job.CurrentLine = 2;   // the G21 line and the first move are behind us: 60 s of work

        job.Eta.HasRemainingTime.Should().BeTrue();
        job.Eta.RemainingTime.TotalSeconds.Should().BeApproximately(30d, 1e-3,
            "one sixty-second move left, at the rate the machine kept so far");
        job.Eta.EstimatedTotalTime.TotalSeconds.Should().BeApproximately(60d, 1e-3);
        job.Eta.IsPending.Should().BeFalse();
    }

    /// <summary>
    /// Before there is anything to measure, the read-out says so: a job that has just started must not show a
    /// number nobody can stand behind, and progress through lines that cost nothing is not progress.
    /// </summary>
    [Fact]
    public void BeforeEnoughHasRun_SaysItCannotPredictYet()
    {
        var (job, runner) = JobWithTwoMinuteProgram();
        WaitFor(() => job.Eta.HasEstimatedTotalTime);

        Start(runner);
        job.Eta.IsPending.Should().BeTrue("a running job with no rate yet says it is still working it out");

        job.ElapsedTime = TimeSpan.FromSeconds(30);
        job.CurrentLine = 1;   // only the G21 line is behind us, which is no work at all

        job.Eta.HasRemainingTime.Should().BeFalse();
        job.Eta.IsPending.Should().BeTrue();
    }

    /// <summary>
    /// A finished job is not "still working it out": the read-out goes quiet with the job, so the status bar
    /// does not keep advertising a prediction for a program that is over.
    /// </summary>
    [Fact]
    public void TheJobEnds_TheReadoutGoesQuiet()
    {
        var (job, runner) = JobWithTwoMinuteProgram();
        WaitFor(() => job.Eta.HasEstimatedTotalTime);
        Start(runner);
        job.ElapsedTime = TimeSpan.FromSeconds(30);
        job.CurrentLine = 2;
        job.Eta.HasRemainingTime.Should().BeTrue();

        runner.StateChanged += Raise.Event<EventHandler<JobState>>(runner, JobState.Completed);

        job.Eta.IsActive.Should().BeFalse();
        job.Eta.IsPending.Should().BeFalse("a finished job is not still being worked out");
    }

    /// <summary>
    /// A rewind keeps the program and its estimate but drops the prediction: the rate measured on the
    /// previous run is not this run's, and the read-out says so until the new run has earned one.
    /// </summary>
    [Fact]
    public async Task Rewind_KeepsTheEstimateAndDropsThePrediction()
    {
        var (job, runner) = JobWithTwoMinuteProgram();
        WaitFor(() => job.Eta.HasEstimatedTotalTime);
        Start(runner);
        job.ElapsedTime = TimeSpan.FromSeconds(30);
        job.CurrentLine = 2;
        job.Eta.HasRemainingTime.Should().BeTrue();

        await job.ResetCommand.ExecuteAsync(null);
        runner.StateChanged += Raise.Event<EventHandler<JobState>>(runner, JobState.Idle);

        job.Eta.HasEstimatedTotalTime.Should().BeTrue("the program is still loaded, so its estimate stands");
        job.Eta.HasRemainingTime.Should().BeFalse();
        job.Eta.IsPending.Should().BeFalse("nothing is running");
    }

    [Fact]
    public void Unload_DropsTheEstimate()
    {
        var (job, _) = JobWithTwoMinuteProgram();
        WaitFor(() => job.Eta.HasEstimatedTotalTime);

        job.UnloadFileCommand.Execute(null);

        job.Eta.HasEstimatedTotalTime.Should().BeFalse();
        job.Eta.HasRemainingTime.Should().BeFalse();
        job.Eta.EstimatedTotalTime.Should().Be(TimeSpan.Zero);
    }

    /// <summary>
    /// The path the app takes: the composition root resolves the job view model, its read-out and the
    /// estimator, and loading a file through the runner is what starts the estimate.
    /// </summary>
    [Fact]
    public async Task LoadFile_ThroughTheAppComposition_EstimatesTheProgram()
    {
        using ServiceProvider provider = SharedComposition.Create().BuildServiceProvider();
        var job = provider.GetRequiredService<JobViewModel>();

        string path = Path.Combine(Path.GetTempPath(), $"grblpilot-eta-{Guid.NewGuid():N}.nc");
        await File.WriteAllLinesAsync(path, ["G21", "G1 X60 F60"]);

        try
        {
            await job.LoadFileCommand.ExecuteAsync(path);

            WaitFor(() => job.Eta.HasEstimatedTotalTime);

            job.Eta.EstimatedTotalTime.TotalSeconds.Should().BeApproximately(60d, 1e-3,
                "the estimate is built off the UI thread, once the program is in the runner");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Wait for a background estimate to land (the read-out builds it off the UI thread).</summary>
    private static void WaitFor(Func<bool> condition, int timeoutMs = 5000)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && stopwatch.ElapsedMilliseconds < timeoutMs)
            System.Threading.Thread.Sleep(10);

        condition().Should().BeTrue("the estimate must arrive within {0}ms", timeoutMs);
    }
}
