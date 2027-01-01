using GrblPilot.Core.Job;

namespace GrblPilot.UnitTests.Job;

/// <summary>
/// Pins the live prediction: when it is allowed to say anything, how it is measured, and how a wrong
/// model is corrected by what the machine actually does. Every case here is arithmetic on a program
/// whose work is easy to count, so the expected numbers can be read off the test.
/// </summary>
public class JobEtaTests
{
    /// <summary>A hundred seconds of program, one second per line.</summary>
    private static JobEta HundredSeconds() => new(JobTimeEstimate.Uniform(100));

    [Fact]
    public void Update_TooLittleBehindIt_SaysNothing()
    {
        JobEta eta = HundredSeconds();

        eta.Update(1d, 1).HasEstimate.Should().BeFalse("one second of work is not a rate");
        eta.Update(30d, 2).HasEstimate.Should().BeFalse("two seconds of work is still not a rate");
        eta.Sample.Should().Be(JobEtaSample.Pending);

        eta.Update(30d, 3).HasEstimate.Should().BeTrue("the work gate is passed and the run is old enough");
    }

    [Fact]
    public void Update_TooYoungASample_SaysNothing()
    {
        JobEta eta = new(JobTimeEstimate.Uniform(10_000));

        eta.Update(1d, 500).HasEstimate.Should().BeFalse(
            "500 s of work in one real second is start-up, not the program's rate");
    }

    /// <summary>
    /// The prediction is <c>work left × measured rate</c>. A machine that runs at half the modelled rate
    /// therefore leaves twice as long as the model says is left.
    /// </summary>
    [Fact]
    public void Update_ProjectsTheWorkLeftAtTheMeasuredRate()
    {
        JobEta eta = HundredSeconds();

        JobEtaSample sample = eta.Update(20d, 40);

        sample.HasEstimate.Should().BeTrue();
        sample.Remaining.TotalSeconds.Should().BeApproximately(30d, 1e-6, "60 s of work left at half rate");
        sample.Total.TotalSeconds.Should().BeApproximately(50d, 1e-6, "20 s run plus 30 s left");
    }

    /// <summary>
    /// The model's own errors are absorbed by measuring: a rate taken from the machine is what the rest of
    /// the program is projected at, so a guessed rapid rate does not decide the prediction.
    /// </summary>
    [Fact]
    public void Update_WithAMachineSlowerThanTheModel_DoublesWhatIsLeft()
    {
        JobEta eta = HundredSeconds();

        JobEtaSample sample = eta.Update(80d, 40);

        sample.Remaining.TotalSeconds.Should().BeApproximately(120d, 1e-6, "60 s of work left at double rate");
        sample.Total.TotalSeconds.Should().BeApproximately(200d, 1e-6);
    }

    /// <summary>
    /// A single wild observation (a stall, a long tool change the sender did not see) may not turn into a
    /// prediction of hours: the rate moves at most by <see cref="JobEta.RateChangeLimit"/> per observation.
    /// </summary>
    [Fact]
    public void Update_AnOutlier_MayOnlyMoveTheRateSoFar()
    {
        JobEta eta = HundredSeconds();
        eta.Update(40d, 40).Total.TotalSeconds.Should().BeApproximately(100d, 1e-6, "rate 1 to begin with");

        JobEtaSample sample = eta.Update(160d, 41);

        // The observed rate is 3.9×; clamped to 3× and given a quarter of the weight, the rate is 1.5.
        sample.Remaining.TotalSeconds.Should().BeApproximately(88.5d, 1e-6, "59 s of work left at rate 1.5");
    }

    /// <summary>The measured rate converges on what the machine keeps doing, not on the first sample.</summary>
    [Fact]
    public void Update_KeepsConvergingOnTheObservedRate()
    {
        JobEta eta = HundredSeconds();
        eta.Update(10d, 10);   // rate 1 to begin with

        // From here every line takes two real seconds, so the ratio settles on 2.
        JobEtaSample sample = JobEtaSample.Pending;
        for (int i = 1; i <= 20; i++)
        {
            sample = eta.Update(20d + (2d * i), 10 + i);
        }

        double remaining = sample.Remaining.TotalSeconds;
        remaining.Should().BeInRange(126d, 154d, "70 s of work left at a rate converging on 2");
    }

    [Fact]
    public void Update_RepeatedObservation_DoesNotCountTwice()
    {
        JobEta eta = HundredSeconds();

        JobEtaSample first = eta.Update(20d, 40);
        JobEtaSample again = eta.Update(20d, 40);

        again.Should().Be(first);
    }

    [Fact]
    public void Update_AtTheEndOfTheProgram_LeavesNothing()
    {
        JobEta eta = HundredSeconds();

        JobEtaSample sample = eta.Update(200d, 100);

        sample.Remaining.Should().Be(TimeSpan.Zero);
        sample.Total.TotalSeconds.Should().BeApproximately(200d, 1e-6);
    }

    [Fact]
    public void Update_BeyondTheEndOfTheProgram_StillLeavesNothing()
    {
        JobEta eta = HundredSeconds();

        JobEtaSample sample = eta.Update(250d, 140);

        sample.Remaining.Should().Be(TimeSpan.Zero);
        sample.Total.TotalSeconds.Should().BeApproximately(250d, 1e-6);
    }

    /// <summary>
    /// Rerunning the same program (rewind) belongs to the new run: the rate measured on the previous one
    /// is forgotten, so the read-out goes back to "no prediction" instead of projecting a stale rate.
    /// </summary>
    [Fact]
    public void Reset_ForgetsTheMeasuredRate()
    {
        JobEta eta = HundredSeconds();
        eta.Update(20d, 40).HasEstimate.Should().BeTrue();

        eta.Reset();

        eta.Sample.Should().Be(JobEtaSample.Pending);
        eta.Update(1d, 1).HasEstimate.Should().BeFalse("the new run has to earn its own rate");
    }

    /// <summary>
    /// The gate never asks for more work than a short program has — it is half the program at most — so a
    /// program that runs in seconds still gets an answer instead of waiting for work that will never come.
    /// </summary>
    [Fact]
    public void Update_AShortProgram_IsGatedByItsOwnSize()
    {
        JobEta eta = new(new JobTimeEstimate(Enumerable.Repeat(0.5d, 4)));   // 2 s of work

        eta.Update(0.5d, 2).HasEstimate.Should().BeFalse("the run is younger than the elapsed gate");

        JobEtaSample sample = eta.Update(2d, 2);

        sample.HasEstimate.Should().BeTrue("half of a two-second program is as much as the gate can ask");
        sample.Remaining.TotalSeconds.Should().BeApproximately(2d, 1e-6, "1 s of work left at the measured rate of 2");
    }

    [Fact]
    public void SetOverrides_ScalesFeedAndRapidSeparately_AndUpdatesImmediately()
    {
        // Line 0: 10s feed (already done), Line 1: 60s feed, Line 2: 20s rapid
        var estimate = new JobTimeEstimate(feedSeconds: [10d, 60d, 0d], rapidSeconds: [0d, 0d, 20d]);
        var eta = new JobEta(estimate);

        JobEtaSample initial = eta.Update(10d, 1); // measured rate = 1.0
        initial.Remaining.TotalSeconds.Should().BeApproximately(80d, 1e-6);

        // 50% feed override doubles the remaining 60s feed (120s), leaving the 20s rapid unchanged -> 140s
        eta.SetOverrides(feedOverridePercent: 50, rapidOverridePercent: 100);
        eta.Sample.Remaining.TotalSeconds.Should().BeApproximately(140d, 1e-6);

        // 25% rapid override quadruples the remaining 20s rapid (80s) -> 120 + 80 = 200s
        eta.SetOverrides(feedOverridePercent: 50, rapidOverridePercent: 25);
        eta.Sample.Remaining.TotalSeconds.Should().BeApproximately(200d, 1e-6);
        eta.Sample.Total.TotalSeconds.Should().BeApproximately(210d, 1e-6);
    }
}
