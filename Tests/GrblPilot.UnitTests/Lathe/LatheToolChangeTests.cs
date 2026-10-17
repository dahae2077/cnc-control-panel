/*
 * LatheToolChangeTests.cs - part of ioSender test library
 *
 * A tool change is a step like the others: said, kept in the script, written into the program.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.UnitTests.Lathe;

/// <summary>
/// One job that roughs, finishes and threads needs more than one tool. The step that changes it is
/// carried through every form a sequence takes — the operator's script, the program, the sentence the
/// console says — and it cuts nothing, so the material and the checks are left alone.
/// </summary>
public class LatheToolChangeTests
{
    private static readonly LatheParameters Settings = new()
    {
        StockDiameter = 40, StockLength = 60, FeedRate = 200, SpindleRpm = 800, Clearance = 2,
    };

    /// <summary>The script keeps the tool's number, and reads it back as the same step.</summary>
    [Fact]
    public void AScript_KeepsTheToolChange()
    {
        var script = new LatheScript();
        LatheSequence sequence = new()
        {
            Settings = Settings,
            Steps = [LatheStep.ToolChange(2), LatheStep.Facing(1)],
        };

        script.Write(sequence).Should().Contain("공구 번호 = 2");

        LatheSequence read = script.Read(script.Write(sequence)).Sequence!;

        read.Steps[0].Type.Should().Be(LatheStepType.ToolChange);
        read.Steps[0].ToolNumber.Should().Be(2);
    }

    /// <summary>A tool change with no number is not invented — the line is reported instead.</summary>
    [Fact]
    public void AScriptLineWithoutAToolNumber_IsReported()
    {
        var script = new LatheScript();

        LatheScriptResult result = script.Read("공구 번호 = 0");

        result.Ok.Should().BeFalse();
        result.Issues.Should().ContainSingle(issue => issue.Error == LatheScriptError.MissingValue);
    }

    /// <summary>
    /// The program clears the work first, then changes the tool and applies its offset; the spindle
    /// counts as stopped, so the next cut starts its own.
    /// </summary>
    [Fact]
    public void TheProgram_RetractsChangesToolsAndRestartsTheSpindle()
    {
        var transpiler = new LatheTranspiler(new LatheProgramGenerator());
        LatheSequence sequence = new()
        {
            Settings = Settings,
            Steps =
            [
                LatheStep.Turning(40, 30, 20),
                LatheStep.ToolChange(2),
                LatheStep.Facing(1),
            ],
        };

        LatheProgram program = transpiler.Transpile(sequence);

        program.IsValid.Should().BeTrue();
        program.Lines.Should().Contain($"T2 M6");
        program.Lines.Should().Contain("G43 H2");

        IReadOnlyList<string> lines = program.Lines;
        int tool = lines.ToList().IndexOf("T2 M6");

        tool.Should().BeGreaterThan(0, "the tool change is written where the step stands");
        lines.ToList().FindLastIndex(tool - 1, line => line.StartsWith("G0 X", StringComparison.Ordinal))
            .Should().Be(tool - 1, "the cross slide is clear before the tool changes");

        lines.Skip(tool).Should().Contain(line => line.StartsWith("M3", StringComparison.Ordinal),
            "the cut after a tool change starts the spindle again");
    }

    /// <summary>The console says the change the way it says every other step.</summary>
    [Fact]
    public void TheConsole_SaysTheToolChange()
    {
        var narrator = new LatheNarrator();
        LatheStep step = LatheStep.ToolChange(3);

        narrator.Step(step, Settings).Should().Be("3번 공구로 바꿉니다.");
        narrator.Summary(step, Settings).Should().Be("공구 3");
    }

    /// <summary>The operator can say it too — with or without the word 번호.</summary>
    [Fact]
    public void TheOperator_CanSayIt()
    {
        var parser = new LatheCommandParser();

        parser.Parse("공구 2", Settings).Step!.ToolNumber.Should().Be(2);
        parser.Parse("공구 번호 3", Settings).Step!.ToolNumber.Should().Be(3);
        parser.Parse("툴 1", Settings).Step!.Type.Should().Be(LatheStepType.ToolChange);
        parser.Parse("공구", Settings).Error.Should().Be(LatheCommandError.MissingValue);
    }

    /// <summary>Changing a tool cuts nothing: the material and the checks are left as they were.</summary>
    [Fact]
    public void AToolChange_CutsNothingAndIsNotWarnedAbout()
    {
        var builder = new LatheMaterialBuilder();
        LatheMaterial material = LatheMaterial.From(new LatheStock(40, 60));

        builder.Apply(material, LatheStep.ToolChange(1), Settings).Should().BeSameAs(material);

        LatheSequence sequence = new() { Settings = Settings, Steps = [LatheStep.ToolChange(1)] };
        new LatheValidator().Check(sequence, new LatheTravel(Cross: 60, Bed: 100)).Should().BeEmpty();
    }
}
