/*
 * MillingJobPreviewTests.cs - part of ioSender test library
 *
 * One setup, several operations: the cumulative picture — one block, every operation's steps on it.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

/// <summary>
/// The multi-operation picture: the stock is drawn once, every operation adds its levels, and the box
/// grows to hold them all.
/// </summary>
public class MillingJobPreviewTests
{
    private readonly MillingPreviewBuilder _builder = new();

    [Fact]
    public void Job_AccumulatesTheOperationsOnOneBlock()
    {
        MillingJob job = new()
        {
            Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
            Operations =
            [
                Spec(MillingOperation.Face, tool: 6),
                Spec(MillingOperation.RectangularPocket, tool: 4),
            ],
        };

        MillingPreview preview = _builder.Build(job);

        preview.IsValid.Should().BeTrue();
        preview.Features.Should().HaveCount(2, "each operation has its own finished outline");
        preview.MinX.Should().Be(-5, "the pocket's drawing keeps a 5 mm wall margin");
        preview.MaxX.Should().Be(105);
        preview.Depth.Should().Be(2);
        preview.ToolDiameter.Should().Be(4, "the last operation's cutter");
        preview.Stages[0].Kind.Should().Be(MillingStageKind.Stock);
        preview.Stages.Count(stage => stage.Kind == MillingStageKind.Stock).Should().Be(1,
            "the block is drawn once, not once per operation");
        preview.Stages.Should().Contain(stage => stage.ToolDiameter == 6);
        preview.Stages.Should().Contain(stage => stage.ToolDiameter == 4);
    }

    [Fact]
    public void Job_WithAnInvalidOperation_IsRefused()
    {
        MillingJob job = new()
        {
            Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
            Operations =
            [
                Spec(MillingOperation.RectangularPocket, tool: 8, width: 4, height: 50),
            ],
        };

        _builder.Build(job).IsValid.Should().BeFalse();
    }

    [Fact]
    public void Job_WithoutOperations_IsRefused()
    {
        MillingJob job = new()
        {
            Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
        };

        _builder.Build(job).IsValid.Should().BeFalse();
    }

    // ── Fixtures ────────────────────────────────────────

    private static MillingOperationSpec Spec(MillingOperation operation, double tool = 6,
                                             double width = 100, double height = 50) => new()
    {
        Operation = operation,
        Tool = new MillingTool { Kind = MillingToolKind.EndMill, Diameter = tool },
        Parameters = new MillingParameters
        {
            Width = width,
            Height = height,
            Diameter = 20,
            SlotLength = 30,
            Depth = 2,
            PeckDepth = 2,
            ToolDiameter = tool,
            StepDown = 1,
            StepOverPercent = 50,
            FeedRate = 300,
            PlungeFeedRate = 100,
            SafeZ = 5,
        },
    };
}
