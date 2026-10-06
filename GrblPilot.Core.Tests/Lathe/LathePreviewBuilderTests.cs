/*
 * LathePreviewBuilderTests.cs - part of ioSender test library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.Core.Tests.Lathe;

/// <summary>
/// The wizard's picture of a lathe operation: the steps it draws, the sizes they come down to, and
/// what it refuses to draw.
/// </summary>
/// <remarks>
/// The picture's whole claim is that it is what the program will cut, so the assertions are about the
/// material the steps leave — the diameters they reach, the shape they leave behind, and whether the
/// refusals line up with the generator's. Nothing here needs a controller or a UI.
/// </remarks>
public class LathePreviewBuilderTests
{
    private readonly LathePreviewBuilder _builder = new();

    // ── The shape every picture shares ──────────────────

    /// <summary>Every operation opens with the bar as it is set up, and the picture is bounded.</summary>
    [Fact]
    public void EveryOperation_StartsFromTheStock_AndHasRealBounds()
    {
        foreach (LatheOperation operation in Enum.GetValues<LatheOperation>())
        {
            LathePreview preview = _builder.Build(operation, Default());

            preview.IsValid.Should().BeTrue($"{operation} can be cut with the defaults");
            preview.Stages[0].Kind.Should().Be(LatheStageKind.Stock);
            preview.Stages[0].Profile.Should().AllSatisfy(point =>
                point.Diameter.Should().Be(40, "the bar is the stock diameter before anything is cut"));

            preview.ZBack.Should().BeLessThan(0, "the bar is drawn back towards the chuck");
            preview.ZRight.Should().BeGreaterThanOrEqualTo(0);
            preview.Stages.Count.Should().BeGreaterThan(1, "a cut is at least one step after the stock");
            preview.Finished.Should().NotBeEmpty();
        }
    }

    /// <summary>
    /// The picture and the program agree on the number of passes: the steps after the stock are the
    /// passes the generator writes.
    /// </summary>
    [Fact]
    public void TheSteps_AreThePassesTheGeneratorWrites()
    {
        var generator = new LatheProgramGenerator();
        LatheParameters p = Default() with { StockDiameter = 40, StartDiameter = 20, EndDiameter = 20, StepDown = 2 };

        LathePreview preview = _builder.Build(LatheOperation.Turning, p);
        LatheProgram program = generator.Generate(LatheOperation.Turning, p);

        preview.Stages.Count.Should().Be(program.Passes + 1, "one step per pass, plus the stock it starts from");
    }

    // ── Facing ──────────────────────────────────────────

    /// <summary>Each facing step takes the free end back one step, so the bar just gets shorter.</summary>
    [Fact]
    public void Facing_WalksTheEndBackOneStepAtATime()
    {
        LathePreview preview = _builder.Build(LatheOperation.Facing,
            Default() with { StockDiameter = 40, Depth = 2, StepDown = 1 });

        preview.Stages.Count.Should().Be(3, "the stock and two facing passes");
        preview.Stages[1].Kind.Should().Be(LatheStageKind.Facing);
        preview.Stages[1].Profile[^1].Z.Should().Be(-1);
        preview.Stages[2].Profile[^1].Z.Should().Be(-2, "the face ends where the operator asked");
        preview.Stages.Should().AllSatisfy(stage =>
            stage.Profile[^1].Diameter.Should().Be(40, "facing changes Z, not the diameter"));
    }

    // ── Turning ─────────────────────────────────────────

    /// <summary>
    /// The turning steps come down to size, the last one exactly on the finished line — and a taper
    /// comes out with a size at each end.
    /// </summary>
    [Fact]
    public void Turning_ComesDownToTheFinishedLine()
    {
        LathePreview preview = _builder.Build(LatheOperation.Turning,
            Default() with { StockDiameter = 40, StartDiameter = 20, EndDiameter = 20, Length = 30, StepDown = 2 });

        preview.Stages.Count.Should().Be(6, "5 passes over the stock");

        // Each roughing step is a whole step-down (Ø) above the one after it; the last is the size.
        preview.Stages[1].Profile[^1].Diameter.Should().Be(36);
        preview.Stages[^1].Kind.Should().Be(LatheStageKind.Finishing);
        preview.Stages[^1].Profile[^1].Diameter.Should().Be(20);
        preview.Stages[^1].Profile[1].Z.Should().Be(-30, "the cut is over the length that was asked for");
        preview.Finished[^1].Diameter.Should().Be(20);
    }

    [Fact]
    public void Turning_ATaper_HasASizeAtEachEnd()
    {
        LathePreview preview = _builder.Build(LatheOperation.Turning,
            Default() with { StockDiameter = 40, StartDiameter = 30, EndDiameter = 20, Length = 20, StepDown = 1 });

        // The finished step: Ø30 at the free end, a shoulder out to the stock, and Ø20 where the cut ends.
        preview.Stages[^1].Profile[^1].Diameter.Should().Be(30, "the near end");
        preview.Stages[^1].Profile[1].Diameter.Should().Be(40, "the bar standing behind the cut");
        preview.Stages[^1].Profile[2].Z.Should().Be(-20);
        preview.Stages[^1].Profile[2].Diameter.Should().Be(20, "the far end — the taper's small end");
    }

    // ── Profiling ───────────────────────────────────────

    /// <summary>Profiling turns one diameter and leaves the shoulder standing at the far end.</summary>
    [Fact]
    public void Profiling_TurnsAStep_AndLeavesTheShoulder()
    {
        LathePreview preview = _builder.Build(LatheOperation.Profiling,
            Default() with { StockDiameter = 40, EndDiameter = 20, Length = 20, StepDown = 1 });

        preview.Stages[^1].Profile[^1].Diameter.Should().Be(20, "the turned diameter");
        preview.Stages[^1].Profile[1].Z.Should().Be(-20);

        // The wall at the far end steps out from the turned diameter to the stock: the shoulder.
        preview.Stages[^1].Profile[1].Diameter.Should().Be(40);
        preview.Stages[^1].Profile[2].Z.Should().Be(-20);
        preview.Stages[^1].Profile[2].Diameter.Should().Be(20);
    }

    // ── Grooving ────────────────────────────────────────

    /// <summary>A groove appears a tool width at a time, and reaches the core it was asked for.</summary>
    [Fact]
    public void Grooving_PlungesTheGrooveAWallAtATime()
    {
        LathePreview preview = _builder.Build(LatheOperation.Grooving,
            Default() with { StockDiameter = 40, TargetDiameter = 30, Length = 10, GrooveWidth = 6, ToolWidth = 3 });

        preview.Stages.Count.Should().Be(3, "the stock and two plunges for a 6mm groove with a 3mm tool");
        preview.Stages[^1].Kind.Should().Be(LatheStageKind.Grooving);
        preview.Stages[^1].Profile.Should().Contain(point => Math.Abs(point.Diameter - 30) < 1e-9,
            "the groove is cut down to its core");
    }

    /// <summary>A core of zero parts the work off, which the page names as a parting cut.</summary>
    [Fact]
    public void Grooving_ToTheCentre_IsAPartingCut()
    {
        LathePreview preview = _builder.Build(LatheOperation.Grooving,
            Default() with { StockDiameter = 40, TargetDiameter = 0, Length = 10, GrooveWidth = 3, ToolWidth = 3 });

        preview.Stages[^1].Kind.Should().Be(LatheStageKind.Parting);
        preview.Stages[^1].Profile.Should().Contain(point => point.Diameter == 0, "the tool reaches the axis");
    }

    // ── Boring ──────────────────────────────────────────

    /// <summary>A bore opens out a step at a time, and is finished on the size asked for.</summary>
    [Fact]
    public void Boring_OpensTheHoleOutToSize()
    {
        LathePreview preview = _builder.Build(LatheOperation.Boring,
            Default() with { StartDiameter = 20, TargetDiameter = 24, Length = 20, StepDown = 1 });

        preview.Stages.Should().AllSatisfy(stage => stage.Bore.Should().NotBeEmpty("a bore is the hole it leaves"));
        preview.Stages[0].Bore[0].Diameter.Should().Be(20, "the hole that is already there");
        preview.Stages[^1].Bore[0].Diameter.Should().Be(24, "the finished bore");
        preview.Stages[^1].Kind.Should().Be(LatheStageKind.Boring);
    }

    // ── Threading ───────────────────────────────────────

    /// <summary>Each threading pass cuts the thread deeper, ending at its full height.</summary>
    [Fact]
    public void Threading_CutsTheThreadDeeperEachPass()
    {
        LathePreview preview = _builder.Build(LatheOperation.Threading,
            Default() with { TargetDiameter = 30, Pitch = 1.5, Length = 20, ThreadPasses = 4 });

        preview.Stages.Count.Should().Be(5, "the stock and four thread passes");
        preview.Stages.Should().AllSatisfy(stage => stage.Kind.Should().BeOneOf(LatheStageKind.Stock, LatheStageKind.Threading));

        double firstRoot = preview.Stages[1].Profile.Min(point => point.Diameter);
        double lastRoot = preview.Stages[^1].Profile.Min(point => point.Diameter);

        lastRoot.Should().BeLessThan(firstRoot, "the last pass is the deepest");
        preview.Stages[^1].Profile.Min(point => point.Diameter)
            .Should().BeApproximately(30 - (2 * 0.6134 * 1.5), 1e-3, "the full 60° thread height");
    }

    // ── Each dimension names the field it edits ─────────

    /// <summary>
    /// Every dimension a picture draws names the parameter it measures, so the page can put an input on
    /// the dimension line. An unnamed dimension would be a size the operator could see but not change.
    /// </summary>
    [Fact]
    public void EveryDimension_NamesTheFieldItEdits()
    {
        _builder.Build(LatheOperation.Facing, Default()).Dimensions.Select(d => d.Field)
            .Should().BeEquivalentTo([LatheField.StockDiameter, LatheField.Depth]);

        _builder.Build(LatheOperation.Profiling, Default()).Dimensions.Select(d => d.Field)
            .Should().BeEquivalentTo([LatheField.StockDiameter, LatheField.Length, LatheField.EndDiameter]);

        _builder.Build(LatheOperation.Turning, Default() with { StartDiameter = 30, EndDiameter = 20 })
            .Dimensions.Select(d => d.Field).Should().BeEquivalentTo(
                [LatheField.StockDiameter, LatheField.Length, LatheField.StartDiameter, LatheField.EndDiameter]);

        _builder.Build(LatheOperation.Grooving, Default() with { GrooveWidth = 6 }).Dimensions.Select(d => d.Field)
            .Should().BeEquivalentTo(
                [LatheField.StockDiameter, LatheField.TargetDiameter, LatheField.GrooveWidth]);

        _builder.Build(LatheOperation.Boring, Default()).Dimensions.Select(d => d.Field)
            .Should().BeEquivalentTo([LatheField.TargetDiameter, LatheField.Length]);

        _builder.Build(LatheOperation.Threading, Default()).Dimensions.Select(d => d.Field)
            .Should().BeEquivalentTo([LatheField.TargetDiameter, LatheField.Length]);
    }

    /// <summary>A taper names the size at each end; a straight cut names one and leaves the other out.</summary>
    [Fact]
    public void ATaper_NamesBothEnds_AndAStraightCut_NamesOne()
    {
        _builder.Build(LatheOperation.Turning, Default() with { StartDiameter = 20, EndDiameter = 20 })
            .Dimensions.Should().NotContain(d => d.Field == LatheField.StartDiameter,
                "a straight cut has one size, and naming it twice is noise");

        _builder.Build(LatheOperation.Turning, Default() with { StartDiameter = 30, EndDiameter = 20 })
            .Dimensions.Should().Contain(d => d.Field == LatheField.StartDiameter);
    }

    /// <summary>The number on a dimension is the parameter it names — the box on the line edits it.</summary>
    [Fact]
    public void ADimensionsValue_IsTheParameterItNames()
    {
        LathePreview preview = _builder.Build(LatheOperation.Facing,
            Default() with { StockDiameter = 42, Depth = 1.5 });

        preview.Dimensions.Single(d => d.Field == LatheField.StockDiameter).Value.Should().Be(42);
        preview.Dimensions.Single(d => d.Field == LatheField.Depth).Value.Should().Be(1.5);
    }

    // ── The refusals ────────────────────────────────────

    /// <summary>
    /// Parameters the program refuses are refused by the picture too, so the page shows the reason
    /// instead of a drawing of nothing.
    /// </summary>
    [Theory]
    [InlineData(LatheOperation.Facing, 40, 20, 0)]     // a facing pass with no depth to take
    [InlineData(LatheOperation.Turning, 0, 20, 1)]     // no stock to turn
    [InlineData(LatheOperation.Turning, 40, 40, 1)]    // the finished size is the stock
    public void ParametersThatCannotBeCut_AreNotDrawn(LatheOperation operation, double stock, double size, double depth)
    {
        LathePreview preview = _builder.Build(operation,
            Default() with { StockDiameter = stock, StartDiameter = size, EndDiameter = size, Depth = depth });

        preview.IsValid.Should().BeFalse();
        preview.Stages.Should().BeEmpty("nothing is drawn when there is nothing to cut");
    }

    [Fact]
    public void AGrooveNarrowerThanTheTool_IsNotDrawn()
    {
        LathePreview preview = _builder.Build(LatheOperation.Grooving,
            Default() with { ToolWidth = 3, GrooveWidth = 2 });

        preview.IsValid.Should().BeFalse("the tool is wider than the groove");
    }

    /// <summary>The defaults the page opens on: a Ø40 bar, faced to 1mm, ready to cut.</summary>
    private static LatheParameters Default() => new()
    {
        StockDiameter = 40,
        StartDiameter = 20,
        EndDiameter = 20,
        TargetDiameter = 30,
        Length = 20,
        Depth = 1,
        ToolWidth = 3,
        GrooveWidth = 3,
        Pitch = 1.5,
        ThreadPasses = 4,
        StepDown = 1,
        FeedRate = 200,
        PlungeFeedRate = 50,
        Clearance = 2,
    };
}
