/*
 * LatheScriptTests.cs - part of ioSender test library
 *
 * The console's own file format: a sequence written as Korean text, and read back the same.
 *
 * v0.01 / 2026-10-07 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.Core.Tests.Lathe;

/// <summary>
/// The script is the sequence's text form: writing then reading returns the same sequence, a line a
/// step word opens is a step wherever it stands, and a line that cannot be read is reported by number
/// rather than guessed at.
/// </summary>
public class LatheScriptTests
{
    private readonly LatheScript _script = new();

    /// <summary>
    /// A whole sequence — the shared settings and a step of every kind — survives a write and a read:
    /// the console's "저장했다가 다시 열기" cannot quietly change a program.
    /// </summary>
    [Fact]
    public void ASequence_RoundTripsThroughTheText()
    {
        LatheSequence original = new()
        {
            Settings = new LatheParameters
            {
                StockDiameter = 42.5, FeedRate = 320, PlungeFeedRate = 70, StepDown = 1.25,
                Clearance = 1.5, ToolWidth = 2, SpindleRpm = 1234, SurfaceSpeed = 90, MaxRpm = 1800,
                SpindleMode = SpindleSpeedMode.ConstantSurface, ThreadMethod = ThreadMethod.RepeatedPasses,
            },
            Steps =
            [
                LatheStep.Comment("끝면 정리 (황삭)"),
                LatheStep.Rapid(44.5, 1.5),
                LatheStep.Facing(0.5),
                LatheStep.Turning(30, 24, 40),
                LatheStep.Profiling(20, 15),
                LatheStep.Grooving(18, 12, 2),
                LatheStep.Boring(10, 14, 25),
                LatheStep.Threading(24, 1.25, 18, 5),
                LatheStep.SpindleOn(900, clockwise: false),
                LatheStep.Dwell(0.75),
                LatheStep.Feed(null, 2),
                LatheStep.SpindleOff(),
            ],
        };

        string text = _script.Write(original);
        LatheScriptResult result = _script.Read(text);

        result.Ok.Should().BeTrue();
        result.Sequence.Should().NotBeNull();
        result.Sequence!.Settings.Should().BeEquivalentTo(original.Settings, "the shared settings survive");
        result.Sequence.Steps.Should().BeEquivalentTo(original.Steps, "every kind of step survives");

        // The text is the operator's own language, not GCode.
        text.Should().Contain("단면 깊이").And.Contain("[설정]").And.Contain("[단계]");
        text.Should().NotContain("G1 ").And.NotContain("M30");
    }

    /// <summary>
    /// A step word is what makes a line a step, so a script written without the section headers — the
    /// way an operator trimming the file would leave it — still reads.
    /// </summary>
    [Fact]
    public void AStepWord_IsWhatMakesALineAStep_NotTheSectionHeader()
    {
        LatheScriptResult result = _script.Read(
            """
            소재 = 30
            # 끝면을 조금 깎는다
            단면 깊이 = 2
            이송 X = 32 Z = 1
            """);

        result.Ok.Should().BeTrue();
        result.Sequence!.Settings.StockDiameter.Should().Be(30);
        result.Sequence.Steps.Should().HaveCount(2);
        result.Sequence.Steps[0].Should().Be(LatheStep.Facing(2));
        result.Sequence.Steps[1].Should().Be(LatheStep.Feed(32, 1));
    }

    /// <summary>Comments and blank lines are ignored, wherever they stand.</summary>
    [Fact]
    public void CommentsAndBlankLines_AreIgnored()
    {
        LatheScriptResult result = _script.Read(
            """

            # 머리말
            [단계]

            스핀들정지

            # 끝
            """);

        result.Ok.Should().BeTrue();
        result.Sequence!.Steps.Should().Equal(LatheStep.SpindleOff());
    }

    /// <summary>A line that opens with a word the reader does not know is reported, by number.</summary>
    [Fact]
    public void AWordTheReaderDoesNotKnow_IsReportedByLineNumber()
    {
        LatheScriptResult result = _script.Read(
            "소재 = 40\n황삭 깊이 = 1\n");

        result.Ok.Should().BeFalse();
        result.Sequence.Should().BeNull();
        result.Issues.Should().ContainSingle();
        result.Issues[0].Line.Should().Be(2);
        result.Issues[0].Error.Should().Be(LatheScriptError.UnknownSetting);
    }

    /// <summary>A value that is not a number is a typo, and the reader says so rather than guessing.</summary>
    [Fact]
    public void AValueThatIsNotANumber_IsReported()
    {
        LatheScriptResult step = _script.Read("단면 깊이 = 깊게");
        step.Issues.Should().ContainSingle(i => i.Error == LatheScriptError.BadNumber);

        LatheScriptResult setting = _script.Read("소재 = 넓은");
        setting.Issues.Should().ContainSingle(i => i.Error == LatheScriptError.BadNumber);
    }

    /// <summary>A step that is missing a size it reads is refused: a facing step with no depth cuts nothing.</summary>
    [Fact]
    public void AStepMissingASize_IsRefused()
    {
        LatheScriptResult result = _script.Read("단면");

        result.Ok.Should().BeFalse();
        result.Issues.Should().ContainSingle(i => i.Error == LatheScriptError.MissingValue);

        LatheScriptResult move = _script.Read("급속");
        move.Issues.Should().ContainSingle(i => i.Error == LatheScriptError.MissingValue);
    }

    /// <summary>
    /// One end given for a turn means a straight cut: both sizes are the one that was written, which
    /// is how an operator writes a plain turn without repeating the diameter.
    /// </summary>
    [Fact]
    public void ATurnWithOneSize_IsAStraightCut()
    {
        LatheScriptResult result = _script.Read("외경 시작 = 20 길이 = 30\n외경 끝 = 18 길이 = 10");

        result.Ok.Should().BeTrue();
        result.Sequence!.Steps[0].Should().Be(LatheStep.Turning(20, 20, 30));
        result.Sequence.Steps[1].Should().Be(LatheStep.Turning(18, 18, 10));
    }

    /// <summary>A groove with no width written takes the tool's own width from the settings.</summary>
    [Fact]
    public void AGrooveWithoutAWidth_TakesTheToolsWidth()
    {
        LatheScriptResult result = _script.Read("공구폭 = 2.5\n홈 지름 = 12 길이 = 8");

        result.Ok.Should().BeTrue();
        result.Sequence!.Steps[0].Should().Be(LatheStep.Grooving(12, 8, 2.5));
    }

    /// <summary>The spindle's direction and speed, and a note with spaces, are read as they were written.</summary>
    [Fact]
    public void TheSpindleAndANote_ReadAsWritten()
    {
        LatheScriptResult result = _script.Read("스핀들 회전수 = 950 방향 = 역\n메모 황삭 후 정삭");

        result.Ok.Should().BeTrue();
        result.Sequence!.Steps[0].Should().Be(LatheStep.SpindleOn(950, clockwise: false));
        result.Sequence.Steps[1].Should().Be(LatheStep.Comment("황삭 후 정삭"));
    }

    /// <summary>
    /// The spindle is written <b>스핀들</b>, the word the screens use — it was 주축 until 2026-10-07, and
    /// what is written back must be the current spelling.
    /// </summary>
    [Fact]
    public void TheSpindle_IsWrittenInTheWordsTheScreensUse()
    {
        LatheSequence sequence = new()
        {
            Settings = new LatheParameters { SpindleRpm = 800, SpindleMode = SpindleSpeedMode.ConstantSurface },
            Steps = [LatheStep.SpindleOn(950, clockwise: true), LatheStep.SpindleOff()],
        };

        string text = _script.Write(sequence);

        text.Should().Contain("스핀들모드 = 표면");
        text.Should().Contain("스핀들회전 = 800");
        text.Should().Contain("스핀들 회전수 = 950 방향 = 정");
        text.Should().Contain("스핀들정지");
        text.Should().NotContain("주축");
    }

    /// <summary>
    /// A script written in the earlier wording — 주축, 주축정지, 주축모드, 주축회전 — still loads, so
    /// saving it again is what moves the file, not the operator retyping it.
    /// </summary>
    [Fact]
    public void AScriptInTheEarlierWording_StillLoads()
    {
        LatheScriptResult result = _script.Read(
            "주축모드 = 표면\n주축회전 = 800\n주축 회전수 = 950 방향 = 역\n주축정지");

        result.Ok.Should().BeTrue();
        result.Sequence!.Settings.SpindleMode.Should().Be(SpindleSpeedMode.ConstantSurface);
        result.Sequence.Settings.SpindleRpm.Should().Be(800);
        result.Sequence.Steps[0].Should().Be(LatheStep.SpindleOn(950, clockwise: false));
        result.Sequence.Steps[1].Should().Be(LatheStep.SpindleOff());
    }
}
