/*
 * MillingTimeEstimatorTests.cs - part of ioSender test library
 *
 * The estimate the console says before the operator commits: distance over feed, rapids faster than cuts,
 * and a stop counted for a tool change.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

/// <summary>
/// The time estimate is deliberately rough, but its arithmetic is not: a test can predict what a move
/// costs and assert it.
/// </summary>
public class MillingTimeEstimatorTests
{
    [Fact]
    public void StraightCut_TakesDistanceOverFeed()
    {
        MillingTimeEstimator.Estimate(["G1 X100 F100"]).TotalSeconds
            .Should().BeApproximately(60, 1e-9);
    }

    [Fact]
    public void Rapid_IsFasterThanACut()
    {
        MillingTimeEstimator.Estimate(["G0 X100"]).TotalSeconds
            .Should().BeApproximately(2, 1e-9);
    }

    [Fact]
    public void ToolChange_AddsItsStop()
    {
        MillingTimeEstimator.Estimate(["M0"]).TotalSeconds
            .Should().BeApproximately(15, 1e-9);
    }

    [Fact]
    public void FullCircle_UsesItsCircumference()
    {
        TimeSpan time = MillingTimeEstimator.Estimate(["G0 X3 Y0", "G2 X3 Y0 I-3 J0 F100"]);

        time.TotalSeconds.Should().BeGreaterThan(10,
            "a Ø6 full circle at 100 mm/min is about 11.3 seconds");
    }

    [Fact]
    public void FaceProgram_HasAPositiveEstimate()
    {
        MillingProgram program = new MillingProgramGenerator().Generate(MillingOperation.Face,
            new MillingParameters { Width = 100, Height = 50, Depth = 2, ToolDiameter = 6, StepDown = 1 });

        program.EstimatedTime.Should().BeGreaterThan(TimeSpan.Zero);
    }
}
