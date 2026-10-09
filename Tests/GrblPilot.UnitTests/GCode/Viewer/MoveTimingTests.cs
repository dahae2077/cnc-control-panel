using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// Pins how long a move is charged: distance ÷ rate, the rapid rate for a G0, the programmed feed for a
/// cut, and everything in millimetres per minute. The job's estimate and the viewer's simulation clock
/// are both built on this, so it is stated once, here.
/// </summary>
public class MoveTimingTests
{
    [Fact]
    public void AFeedMove_TakesDistanceOverFeed()
    {
        // Sixty millimetres at 60 mm/min is one minute.
        RunAction move = ViewerTestSupport.Moves("G21", "G1 X60 F60")[0];

        MoveTiming.Seconds(move, MoveTiming.DefaultRapidRate).Should().BeApproximately(60d, 1e-6);
    }

    [Fact]
    public void ARapid_IsTimedAtTheRapidRate_NotTheFeedInEffect()
    {
        // F600 is modal, but a G0 ignores it: 100 mm at 3000 mm/min is two seconds.
        RunAction move = ViewerTestSupport.Moves("G21", "F600", "G0 X100")[0];

        MoveTiming.Seconds(move, 3000d).Should().BeApproximately(2d, 1e-6);
    }

    [Fact]
    public void ACutWithNoFeed_IsTimedAtTheRapidRate_SoABrokenProgramIsNotZero()
    {
        RunAction move = ViewerTestSupport.Moves("G21", "G1 X60")[0];

        MoveTiming.Seconds(move, 3000d).Should().BeApproximately(1.2d, 1e-6);
    }

    [Fact]
    public void AnInchProgram_IsTimedInMillimetresPerMinute()
    {
        // One inch at one inch a minute is still a minute: the distance is converted to millimetres and
        // the feed word was converted by the parser, so the two are in the same frame.
        RunAction move = ViewerTestSupport.Moves("G20", "G1 X1 F1")[0];

        MoveTiming.Seconds(move, MoveTiming.DefaultRapidRate).Should().BeApproximately(60d, 1e-6);
    }

    [Fact]
    public void AZeroLengthMove_TakesNoTime()
    {
        MoveTiming.Seconds(0d, isRapid: false, programmedFeed: 60d, rapidRate: 3000d).Should().Be(0d);
    }

    [Fact]
    public void TheDistanceOverload_AppliesTheSameRule()
    {
        // 60 mm at 60 mm/min, a rapid at the rapid rate, and a missing feed falling back to it.
        MoveTiming.Seconds(60d, isRapid: false, programmedFeed: 60d, rapidRate: 3000d)
            .Should().BeApproximately(60d, 1e-6);

        MoveTiming.Seconds(60d, isRapid: true, programmedFeed: 60d, rapidRate: 3000d)
            .Should().BeApproximately(1.2d, 1e-6);

        MoveTiming.Seconds(60d, isRapid: false, programmedFeed: 0d, rapidRate: 3000d)
            .Should().BeApproximately(1.2d, 1e-6);
    }

    [Fact]
    public void ARapidRateOfZero_FallsBackToTheDefault()
    {
        // A caller with no rate configured must not divide by zero.
        MoveTiming.Seconds(3000d, isRapid: true, programmedFeed: 0d, rapidRate: 0d)
            .Should().BeApproximately(60d, 1e-6);
    }
}
