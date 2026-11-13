/*
 * MillingAdvisorTests.cs - part of ioSender test library
 *
 * The wizard's recommendation: the shipped table, how it follows the cutter, and the refusals that keep
 * a first cut safe.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

/// <summary>
/// The numbers the console reads back before the operator says "이대로".
/// </summary>
public class MillingAdvisorTests
{
    private readonly MillingAdvisor _advisor = new(new MillingLibrary());

    [Fact]
    public void Aluminium_SixMillimetreEndMill_UsesTheTableRow()
    {
        MillingAdvice advice = Advise(MillingOperation.Face, MillingMaterial.Aluminium, Tool(6), depth: 2);

        advice.SpindleRpm.Should().Be(8000);
        advice.FeedRate.Should().Be(300);
        advice.PlungeFeedRate.Should().Be(100);
        advice.StepDown.Should().Be(0.5);
        advice.StepOverPercent.Should().Be(45);
        advice.Passes.Should().Be(4, "2 mm at 0.5 mm a level is four levels");
        advice.IsUsable.Should().BeTrue();
    }

    [Fact]
    public void SmallerTool_TurnsFasterAndFeedsSlower()
    {
        MillingAdvice small = Advise(MillingOperation.Face, MillingMaterial.Aluminium, Tool(3), depth: 2);
        MillingAdvice large = Advise(MillingOperation.Face, MillingMaterial.Aluminium, Tool(6), depth: 2);

        small.SpindleRpm.Should().Be(16000);
        small.FeedRate.Should().Be(150);
        small.StepDown.Should().Be(0.25);
        small.SpindleRpm.Should().BeGreaterThan(large.SpindleRpm);
        small.FeedRate.Should().BeLessThan(large.FeedRate);
    }

    [Fact]
    public void LargerTool_TurnsSlowerAndFeedsFaster()
    {
        MillingAdvice advice = Advise(MillingOperation.Face, MillingMaterial.Aluminium, Tool(12), depth: 2);

        advice.SpindleRpm.Should().Be(4000);
        advice.FeedRate.Should().Be(600);
        advice.StepDown.Should().Be(1.0);
    }

    [Fact]
    public void Drill_PecksAndFeedsSlower()
    {
        MillingAdvice advice = _advisor.Recommend(MillingOperation.Drill, MillingMaterial.Aluminium,
            new MillingTool { Kind = MillingToolKind.Drill, Diameter = 6, FluteLength = 30 },
            new MillingParameters { Depth = 10, ToolDiameter = 6 });

        advice.FeedRate.Should().Be(180, "a drill feeds at 60% of an end mill");
        advice.PeckDepth.Should().Be(2);
        advice.StepDown.Should().Be(2, "a drill's level is a peck");
        advice.Passes.Should().Be(5, "10 mm at 2 mm a peck is five pecks");
    }

    [Fact]
    public void VBit_TakesALighterStepAndSlowerFeed()
    {
        MillingAdvice advice = _advisor.Recommend(MillingOperation.Face, MillingMaterial.Wood,
            new MillingTool { Kind = MillingToolKind.VBit, Diameter = 6 },
            new MillingParameters { Width = 100, Height = 50, Depth = 2, ToolDiameter = 6 });

        advice.FeedRate.Should().Be(560, "a V-bit feeds at 70% of an end mill");
        advice.StepDown.Should().Be(0.75, "and takes half the step-down");
    }

    [Fact]
    public void ApplyTo_ManualSpindle_LeavesTheSpindleToTheOperator()
    {
        MillingAdvice advice = Advise(MillingOperation.Face, MillingMaterial.Aluminium, Tool(6), depth: 2);

        MillingParameters applied = advice.ApplyTo(
            new MillingParameters { Width = 100, Height = 50, Depth = 2 },
            MillingSpindleControl.Manual);

        applied.SpindleRpm.Should().Be(0, "a manual spindle must not put M3 in the program");
        applied.FeedRate.Should().Be(300);
        applied.ToolDiameter.Should().Be(6);
        applied.Depth.Should().Be(2, "the operator's depth is kept");
    }

    [Fact]
    public void ApplyTo_ProgramSpindle_UsesTheAdvisedSpeed()
    {
        MillingAdvice advice = Advise(MillingOperation.Face, MillingMaterial.Aluminium, Tool(6), depth: 2);

        MillingParameters applied = advice.ApplyTo(
            new MillingParameters { Width = 100, Height = 50, Depth = 2 },
            MillingSpindleControl.Program);

        applied.SpindleRpm.Should().Be(8000);
    }

    [Fact]
    public void ToolWiderThanThePocket_IsBlocked()
    {
        MillingAdvice advice = _advisor.Recommend(MillingOperation.RectangularPocket,
            MillingMaterial.Aluminium, Tool(8),
            new MillingParameters { Width = 6, Height = 50, Depth = 2, ToolDiameter = 8 });

        advice.IsUsable.Should().BeFalse();
        advice.Issues.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Job && issue.Remedy == MillingSafetyRemedy.ChangeTool);
    }

    [Fact]
    public void DepthDeeperThanTheFlutes_IsBlockedWithTheOverrun()
    {
        MillingAdvice advice = Advise(MillingOperation.Face, MillingMaterial.Aluminium, Tool(6), depth: 25);

        advice.IsUsable.Should().BeFalse();
        advice.Issues.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Job
            && issue.Remedy == MillingSafetyRemedy.ReduceDepth
            && Math.Abs(issue.AmountMm - 5) < 1e-9);
    }

    private MillingAdvice Advise(MillingOperation operation, MillingMaterial material,
                                 MillingTool tool, double depth) =>
        _advisor.Recommend(operation, material, tool, new MillingParameters
        {
            Width = 100,
            Height = 50,
            Depth = depth,
            ToolDiameter = tool.Diameter,
            StepDown = 1,
        });

    private static MillingTool Tool(double diameter) => new()
    {
        Kind = MillingToolKind.EndMill,
        Diameter = diameter,
    };
}
