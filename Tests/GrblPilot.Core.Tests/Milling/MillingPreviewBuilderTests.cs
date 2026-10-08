/*
 * MillingPreviewBuilderTests.cs - part of ioSender test library
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.Core.Tests.Milling;

/// <summary>
/// The milling wizard's picture of an operation: the block and the feature it is heading for, the steps
/// it draws, the dimensions those steps are measured by, and what it refuses to draw.
/// </summary>
/// <remarks>
/// The picture's whole claim is that it is what the program will cut, so the assertions are about the
/// agreement between the two — how many steps there are, how deep each reaches, and which parameter a
/// dimension names. Nothing here needs a controller or a UI.
/// </remarks>
public class MillingPreviewBuilderTests
{
    private readonly MillingPreviewBuilder _builder = new();

    // ── The shape every picture shares ──────────────────

    /// <summary>Every operation opens with the block, and the feature it aims at is inside the block.</summary>
    [Fact]
    public void EveryOperation_StartsFromTheBlock_AndContainsWhatItAimsAt()
    {
        foreach (MillingOperation operation in Enum.GetValues<MillingOperation>())
        {
            MillingPreview preview = _builder.Build(operation, Default());

            preview.IsValid.Should().BeTrue($"{operation} can be cut with the defaults");
            preview.Stages[0].Kind.Should().Be(MillingStageKind.Stock);
            preview.Stages[0].Paths.Should().BeEmpty("nothing is cut before anything is cut");
            preview.Feature.Should().NotBeEmpty("the finished feature is what the cut aims at");

            preview.Feature.Should().OnlyContain(point =>
                point.X >= preview.MinX - 1e-9 && point.X <= preview.MaxX + 1e-9 &&
                point.Y >= preview.MinY - 1e-9 && point.Y <= preview.MaxY + 1e-9);
        }
    }

    /// <summary>
    /// The picture and the program agree on the number of steps: the steps after the block are the depth
    /// levels the generator writes.
    /// </summary>
    [Fact]
    public void TheSteps_AreTheLevelsTheGeneratorWrites()
    {
        var generator = new MillingProgramGenerator();
        MillingParameters p = Default() with { Depth = 3, StepDown = 1 };

        foreach (MillingOperation operation in Enum.GetValues<MillingOperation>())
        {
            _builder.Build(operation, p).Stages.Count.Should()
                .Be(generator.Generate(operation, p).Passes + 1,
                    $"{operation}: one step per level, plus the block it starts from");
        }
    }

    /// <summary>
    /// The levels come down one after another, and the last reaches the depth that was asked for — which
    /// is what the front view is there to show, because in plan a pocket is the same raster at every one.
    /// </summary>
    [Fact]
    public void EveryLevel_CutsDeeper_AndTheLastReachesTheDepth()
    {
        MillingPreview preview = _builder.Build(MillingOperation.RectangularPocket,
            Default() with { Depth = 4, StepDown = 1 });

        preview.Stages[0].Depth.Should().BeNull("the block has not been cut yet");
        preview.Stages.Skip(1).Select(stage => stage.Depth!.Value).Should().BeInAscendingOrder();
        preview.Stages[^1].Depth.Should().Be(4, "the last level is the full depth");

        preview.Stages.Skip(1).Should().OnlyContain(stage => stage.Cut.Count > 0,
            "every level takes something out of the front view");
        preview.Stages[^1].Tool.Should().NotBeNull("the drawing marks where the tool ends up");
    }

    /// <summary>The plan shows where the tool travels at each level.</summary>
    [Fact]
    public void ThePlan_ShowsWhatEachLevelTravels()
    {
        MillingPreview preview = _builder.Build(MillingOperation.RectangularPocket, Default());

        preview.Stages[0].Paths.Should().BeEmpty();
        preview.Stages.Skip(1).Should().OnlyContain(stage => stage.Paths.Count > 0);
    }

    // ── Each dimension names the field it edits ─────────

    /// <summary>
    /// Every dimension names the parameter it measures, so the drawing can carry an input for it. What
    /// the operation asks for decides which dimensions there are.
    /// </summary>
    [Fact]
    public void EveryDimension_NamesTheFieldItEdits()
    {
        Fields(MillingOperation.Face).Should().BeEquivalentTo(
            [MillingField.Width, MillingField.Height, MillingField.Depth]);

        Fields(MillingOperation.RectangularPocket).Should().BeEquivalentTo(
            [MillingField.Width, MillingField.Height, MillingField.Depth]);

        Fields(MillingOperation.CircularPocket).Should().BeEquivalentTo(
            [MillingField.Diameter, MillingField.Depth]);

        Fields(MillingOperation.Slot).Should().BeEquivalentTo(
            [MillingField.SlotLength, MillingField.Depth]);

        Fields(MillingOperation.Contour).Should().BeEquivalentTo(
            [MillingField.Width, MillingField.Height, MillingField.Depth]);

        Fields(MillingOperation.Drill).Should().BeEquivalentTo([MillingField.Depth]);
    }

    /// <summary>The depth is measured down the front view; the plan sizes are measured in the plan.</summary>
    [Fact]
    public void TheDepth_IsMeasuredInTheFrontView()
    {
        MillingPreview preview = _builder.Build(MillingOperation.Face, Default() with { Depth = 3 });

        MillingDimension depth = preview.Dimensions.Single(d => d.Field == MillingField.Depth);
        depth.View.Should().Be(MillingView.Elevation);
        depth.Value.Should().Be(3);
        depth.From.Should().Be(0, "the depth is measured from the top of the stock");
        depth.To.Should().Be(-3);

        preview.Dimensions.Where(d => d.Field != MillingField.Depth)
            .Should().OnlyContain(d => d.View == MillingView.Plan);
    }

    /// <summary>The number on a dimension is the parameter it names — the box on the line edits it.</summary>
    [Fact]
    public void ADimensionsValue_IsTheParameterItNames()
    {
        MillingPreview preview = _builder.Build(MillingOperation.RectangularPocket,
            Default() with { Width = 42, Height = 24, Depth = 3 });

        preview.Dimensions.Single(d => d.Field == MillingField.Width).Value.Should().Be(42);
        preview.Dimensions.Single(d => d.Field == MillingField.Height).Value.Should().Be(24);
        preview.Dimensions.Single(d => d.Field == MillingField.Depth).Value.Should().Be(3);
    }

    // ── The refusals ────────────────────────────────────

    /// <summary>
    /// Parameters the program refuses are refused by the picture too, so the page shows the reason
    /// instead of a drawing of nothing.
    /// </summary>
    [Fact]
    public void WhatCannotBeCut_IsNotDrawn()
    {
        _builder.Build(MillingOperation.Face, Default() with { Width = 0 }).IsValid.Should().BeFalse();
        _builder.Build(MillingOperation.Face, Default() with { Width = 0 }).Stages.Should().BeEmpty();

        _builder.Build(MillingOperation.Contour, Default() with { Height = 0 }).IsValid.Should().BeFalse();
        _builder.Build(MillingOperation.Slot, Default() with { SlotLength = 0 }).IsValid.Should().BeFalse();
        _builder.Build(MillingOperation.Drill, Default() with { PeckDepth = 0 }).IsValid.Should().BeFalse();

        _builder.Build(MillingOperation.RectangularPocket, Default() with { Width = 4 })
            .IsValid.Should().BeFalse("a pocket narrower than the Ø6 tool cannot be cleared");

        _builder.Build(MillingOperation.CircularPocket, Default() with { Diameter = 6 })
            .IsValid.Should().BeFalse("a hole no wider than the tool cannot be bored");
    }

    /// <summary>The fields the dimensions of one operation name.</summary>
    private IEnumerable<MillingField?> Fields(MillingOperation operation) =>
        _builder.Build(operation, Default()).Dimensions.Select(dimension => dimension.Field);

    /// <summary>The defaults the page opens on.</summary>
    private static MillingParameters Default() => new()
    {
        Width = 100,
        Height = 50,
        Diameter = 20,
        SlotLength = 30,
        Depth = 2,
        PeckDepth = 2,
        ToolDiameter = 6,
        StepDown = 1,
        StepOverPercent = 50,
        FeedRate = 300,
        PlungeFeedRate = 100,
        SafeZ = 5,
    };
}
