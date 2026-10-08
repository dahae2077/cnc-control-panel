/*
 * LatheProgramMapTests.cs - part of ioSender test library
 *
 * The two views of one lathe program — the operator's script and the GCode that runs — and the map
 * between them.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.Core.Tests.Lathe;

/// <summary>
/// A step is one line of the script and a block of lines in the program, and the map says which: that
/// is what lets a click on a script line select the program lines it stands for, and the machine
/// reaching a program line light up the script line that asked for it.
/// </summary>
public class LatheProgramMapTests
{
    private readonly LatheScript _script = new();
    private readonly LatheTranspiler _transpiler = new(new LatheProgramGenerator());

    /// <summary>A rapid (one line of program) and a facing pass (several).</summary>
    private static LatheSequence Sequence => new()
    {
        Settings = new LatheParameters { StockDiameter = 40, FeedRate = 200, SpindleRpm = 800 },
        Steps =
        [
            LatheStep.Rapid(44, 2),
            LatheStep.Facing(2),
        ],
    };

    /// <summary>
    /// The script and the program open with the same comment block — the same number of lines, saying
    /// the same thing in each language — so the two views start on the same line.
    /// </summary>
    [Fact]
    public void ThePreface_IsWrittenLineForLineInBothViews()
    {
        LatheSequence sequence = Sequence;

        LatheScriptOutline script = _script.Outline(sequence);
        LatheProgram program = _transpiler.Transpile(sequence);

        script.Lines[0].Should().Be("# 선반 시퀀스 — GrblPilot · 2단계");
        script.Lines[1].Should().StartWith("# X는 지름");
        script.Lines[2].Should().StartWith("# '#'");

        program.Lines[0].Should().Be("(Lathe sequence - GrblPilot, 2 steps)");
        program.Lines[1].Should().StartWith("(X is a diameter G7");
        program.Lines[2].Should().StartWith("('#' starts a comment");
        program.Lines[3].Should().Be("G21", "the frame follows the preface");

        script.Header.Should().BeGreaterThan(3, "the settings and the section heading follow it");
    }

    /// <summary>
    /// A script step line stands for the block of program lines that step wrote — the one line of the
    /// script and the several of the program are the same cut. The block starts at the spindle the step
    /// needed, because that is what the step caused.
    /// </summary>
    [Fact]
    public void AScriptStepLine_StandsForTheProgramLinesThatStepWrote()
    {
        LatheSequence sequence = Sequence;
        LatheScriptOutline script = _script.Outline(sequence);
        LatheProgram program = _transpiler.Transpile(sequence);
        LatheProgramMap map = LatheProgramMap.Build(script, program);

        map.Steps.Should().Be(2);

        int rapidLine = script.StepLines[0];
        LatheStepSpan? rapid = map.GCodeLinesFor(rapidLine);

        rapid.Should().NotBeNull("the rapid's script line is a step");
        rapid!.Count.Should().Be(1, "a rapid is one line");
        program.Lines[rapid.Start].Should().Be("G0 X44 Z2");

        int facingLine = script.StepLines[1];
        LatheStepSpan? facing = map.GCodeLinesFor(facingLine);

        facing.Should().NotBeNull("the facing pass's script line is a step");
        facing!.Count.Should().BeGreaterThan(1, "a facing pass is several moves");
        program.Lines[facing.Start].Should().Be("M3 S800", "the spindle the pass needed comes first");
        program.Lines[facing.Last].Should().Be("G0 X44", "and it ends clear of the work");

        // And back: the machine reaching a program line names the script line that asked for it.
        map.ScriptLineFor(rapid.Start).Should().Be(rapidLine);
        map.ScriptLineFor(facing.Start).Should().Be(facingLine);
        map.ScriptLineFor(facing.Last).Should().Be(facingLine);
    }

    /// <summary>
    /// The lines that belong to the program's own frame rather than to a step — the preface, the units
    /// and the park at the end — stand for no script step.
    /// </summary>
    [Fact]
    public void TheProgramsOwnFrame_StandsForNoStep()
    {
        LatheProgram program = _transpiler.Transpile(Sequence);
        LatheProgramMap map = LatheProgramMap.Build(_script.Outline(Sequence), program);

        map.ScriptLineFor(0).Should().BeNull("the preface");
        map.ScriptLineFor(program.Lines.Count - 1).Should().BeNull("the end of the program");

        // And the script's lines that are not steps — the preface, the settings, the heading.
        map.GCodeLinesFor(0).Should().BeNull("the preface");
        map.GCodeLinesFor(map.ScriptStepLines[0] - 1).Should().BeNull("the section heading");
    }

    /// <summary>
    /// A script and a program that do not describe the same sequence are refused rather than tied up
    /// wrongly: a mismatched pairing would highlight the wrong lines.
    /// </summary>
    [Fact]
    public void AScriptAndAProgramThatDoNotMatch_AreRefused()
    {
        LatheScriptOutline script = _script.Outline(Sequence);
        LatheProgram program = _transpiler.Transpile(LatheSequence.Empty);

        Action build = () => LatheProgramMap.Build(script, program);

        build.Should().Throw<ArgumentException>();
    }
}
