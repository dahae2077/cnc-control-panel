/*
 * MillingJobProgramTests.cs - part of ioSender test library
 *
 * One setup, several operations: one program, in the operator's order, with a stop wherever the cutter
 * changes.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

/// <summary>
/// The multi-operation program: it carries every operation in order, stops at a tool change, and keeps
/// the job's spindle policy.
/// </summary>
public class MillingJobProgramTests
{
    private readonly MillingProgramGenerator _generator = new();

    [Fact]
    public void Job_RunsTheOperationsInOrder_AndStopsForAToolChange()
    {
        MillingProgram program = _generator.Generate(Job(Face(6), Pocket(4)));

        program.IsValid.Should().BeTrue();
        program.Operations.Should().Be(2);
        program.ToolChanges.Should().Be(1);
        program.Lines.Should().Contain("M0 (tool change: 6 -> 4)");
        program.Lines.Count(line => line == "M30").Should().Be(1, "the program ends once");

        List<string> lines = program.Lines.ToList();
        int face = lines.FindIndex(line => line.Contains("face 100x50", StringComparison.Ordinal));
        int pocket = lines.FindIndex(line => line.Contains("pocket 30x20", StringComparison.Ordinal));
        int stop = lines.FindIndex(line => line.StartsWith("M0 ", StringComparison.Ordinal));

        face.Should().BeGreaterThanOrEqualTo(0);
        pocket.Should().BeGreaterThan(face, "the pocket runs after the face");
        stop.Should().BeGreaterThan(face).And.BeLessThan(pocket,
            "the stop belongs between the operations, not before the first or inside the second");
    }

    [Fact]
    public void Job_WithOneCutter_HasNoToolChangeStop()
    {
        MillingProgram program = _generator.Generate(Job(Face(6), Face(6)));

        program.ToolChanges.Should().Be(0);
        program.Lines.Should().NotContain(line => line.StartsWith("M0 ", StringComparison.Ordinal));
    }

    [Fact]
    public void Job_ManualSpindle_NeverStartsTheSpindle()
    {
        MillingOperationSpec face = Face(6) with
        {
            Parameters = Params(6) with { SpindleRpm = 8000 },
        };

        MillingProgram program = _generator.Generate(Job(face));

        program.Lines.Should().NotContain(line => line.StartsWith("M3 ", StringComparison.Ordinal),
            "the operator starts the spindle by hand");
        program.Lines.Should().NotContain(line => line.StartsWith("M5", StringComparison.Ordinal));
    }

    [Fact]
    public void Job_ProgramSpindle_StartsAndStopsTheSpindle()
    {
        MillingOperationSpec face = Face(6) with
        {
            Parameters = Params(6) with { SpindleRpm = 8000 },
        };

        MillingProgram program = _generator.Generate(Job(face) with
        {
            SpindleControl = MillingSpindleControl.Program,
        });

        program.Lines.Should().Contain("M3 S8000");
        program.Lines.Should().Contain("M5");
    }

    [Fact]
    public void Job_WithAnInconsistentCutter_IsRefused()
    {
        MillingOperationSpec spec = Face(6) with { Tool = Tool(4) };

        MillingProgram program = _generator.Generate(Job(spec));

        program.IsValid.Should().BeFalse();
        program.Error.Should().Be(MillingError.InvalidDimensions);
    }

    [Fact]
    public void Job_WithoutOperations_IsRefused()
    {
        MillingProgram program = _generator.Generate(new MillingJob
        {
            Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
        });

        program.IsValid.Should().BeFalse();
    }

    // ── Fixtures ────────────────────────────────────────

    private static MillingTool Tool(double diameter) => new()
    {
        Kind = MillingToolKind.EndMill,
        Diameter = diameter,
    };

    private static MillingParameters Params(double tool, double spindleRpm = 0) => new()
    {
        Width = 100,
        Height = 50,
        Depth = 2,
        ToolDiameter = tool,
        StepDown = 1,
        StepOverPercent = 50,
        FeedRate = 300,
        PlungeFeedRate = 100,
        SafeZ = 5,
        SpindleRpm = spindleRpm,
    };

    private static MillingOperationSpec Face(double tool = 6) => new()
    {
        Operation = MillingOperation.Face,
        Tool = Tool(tool),
        Parameters = Params(tool),
    };

    private static MillingOperationSpec Pocket(double tool = 6) => new()
    {
        Operation = MillingOperation.RectangularPocket,
        Tool = Tool(tool),
        Parameters = Params(tool) with { Width = 30, Height = 20 },
    };

    private static MillingJob Job(params MillingOperationSpec[] operations) => new()
    {
        Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
        Operations = operations,
    };
}
