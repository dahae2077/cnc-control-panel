/*
 * LatheValidatorTests.cs - part of ioSender test library
 *
 * A sequence read against the bar and the machine: what does not fit is said, not enforced.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.UnitTests.Lathe;

/// <summary>
/// Nothing is refused: a cut that reaches into the chuck, a slide that runs out of stroke, a spindle
/// with no ceiling and a console with no bar are each reported with the step and the numbers.
/// </summary>
public class LatheValidatorTests
{
    private readonly LatheValidator _validator = new();

    private static readonly LatheParameters Settings = new()
    {
        StockDiameter = 40, StockLength = 60, StartDiameter = 10, Length = 20, Depth = 1,
    };

    /// <summary>A sequence that fits raises nothing — the console stays quiet while the work is sound.</summary>
    [Fact]
    public void ASequenceThatFits_RaisesNothing()
    {
        LatheSequence sequence = new()
        {
            Settings = Settings,
            Steps = [LatheStep.Facing(1), LatheStep.Turning(40, 30, 40), LatheStep.Rapid(45, 2)],
        };

        _validator.Check(sequence, new LatheTravel(Cross: 60, Bed: 100)).Should().BeEmpty();
        _validator.Check(sequence, LatheTravel.None).Should().BeEmpty(
            "an unknown stroke is not a warning — we have not heard, not 'it will not fit'");
    }

    /// <summary>A console with no bar says so, because nothing can be cut until one is added.</summary>
    [Fact]
    public void NoBar_IsSaid()
    {
        LatheSequence empty = LatheSequence.Empty with
        {
            Settings = Settings with { StockDiameter = 0, StockLength = 0 },
        };

        var warnings = _validator.Check(empty, LatheTravel.None);

        warnings.Should().ContainSingle(warning => warning.Kind == LatheWarningKind.NoStock);
    }

    /// <summary>Constant surface speed with no ceiling can spin the chuck past what it is good for.</summary>
    [Fact]
    public void ConstantSurfaceSpeedWithoutACeiling_IsSaid()
    {
        LatheSequence sequence = new()
        {
            Settings = Settings with
            {
                SpindleMode = SpindleSpeedMode.ConstantSurface, SurfaceSpeed = 120, MaxRpm = 0,
            },
        };

        _validator.Check(sequence, LatheTravel.None)
            .Should().ContainSingle(warning => warning.Kind == LatheWarningKind.NoSpindleCeiling);

        LatheSequence capped = sequence with { Settings = sequence.Settings with { MaxRpm = 2000 } };
        _validator.Check(capped, LatheTravel.None)
            .Should().NotContain(warning => warning.Kind == LatheWarningKind.NoSpindleCeiling);
    }

    /// <summary>A cut deeper than the bar sticks out runs into the chuck, and says which step and how far.</summary>
    [Fact]
    public void ACutDeeperThanTheBar_IsAChuckCollision()
    {
        LatheSequence sequence = new()
        {
            Settings = Settings,
            Steps = [LatheStep.Facing(1), LatheStep.Turning(40, 30, 70)],
        };

        LatheWarning warning = _validator.Check(sequence, LatheTravel.None)
            .Should().ContainSingle(item => item.Kind == LatheWarningKind.ChuckCollision).Subject;

        warning.StepIndex.Should().Be(1);
        warning.Axis.Should().Be('Z');
        warning.Value.Should().Be(-70);
        warning.Limit.Should().Be(-60);
    }

    /// <summary>A rapid past the back of the bar is a collision too — the console cannot tell it from a cut.</summary>
    [Fact]
    public void AMoveBehindTheBar_IsAChuckCollision()
    {
        LatheSequence sequence = new()
        {
            Settings = Settings,
            Steps = [LatheStep.Rapid(null, -80)],
        };

        _validator.Check(sequence, LatheTravel.None)
            .Should().ContainSingle(warning => warning.Kind == LatheWarningKind.ChuckCollision);
    }

    /// <summary>A slide that cannot reach the cut is out of stroke, on the axis it runs out of.</summary>
    [Fact]
    public void ASlideThatCannotReach_IsOutOfStroke()
    {
        LatheSequence sequence = new()
        {
            Settings = Settings with { StockLength = 100 },
            Steps = [LatheStep.Turning(45, 30, 70)],
        };

        IReadOnlyList<LatheWarning> warnings = _validator.Check(sequence, new LatheTravel(Cross: 40, Bed: 50));

        warnings.Should().Contain(warning =>
            warning.Kind == LatheWarningKind.StrokeExceeded && warning.Axis == 'X' &&
            warning.Value == 45 && warning.Limit == 40);
        warnings.Should().Contain(warning =>
            warning.Kind == LatheWarningKind.StrokeExceeded && warning.Axis == 'Z' && warning.Value == -70);
        warnings.Should().NotContain(warning => warning.Kind == LatheWarningKind.ChuckCollision);
    }

    /// <summary>Every warning carries the step it is about, so the console can point at the row.</summary>
    [Fact]
    public void EachWarning_NamesItsStep()
    {
        LatheSequence sequence = new()
        {
            Settings = Settings,
            Steps = [LatheStep.Facing(70), LatheStep.Dwell(1), LatheStep.Comment("메모")],
        };

        LatheWarning warning = _validator.Check(sequence, LatheTravel.None)
            .Should().ContainSingle().Subject;

        warning.Kind.Should().Be(LatheWarningKind.ChuckCollision);
        warning.StepIndex.Should().Be(0);
    }
}
