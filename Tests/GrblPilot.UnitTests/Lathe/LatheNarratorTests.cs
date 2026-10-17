/*
 * LatheNarratorTests.cs - part of ioSender test library
 *
 * The console says what it is about to do, in the operator's own words.
 *
 * v0.01 / 2026-10-17 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.UnitTests.Lathe;

/// <summary>
/// Every step reads back as the sentence a turner would say, a whole sequence reads as one line, and
/// the numbers in them are written the same way wherever the console runs.
/// </summary>
public class LatheNarratorTests
{
    private readonly LatheNarrator _narrator = new();

    private static readonly LatheParameters Default = new()
    {
        StockDiameter = 40, FeedRate = 200, StepDown = 1, SpindleRpm = 800,
    };

    /// <summary>Facing names the size taken off the end, which is the number the operator typed.</summary>
    [Fact]
    public void Facing_SaysTheDepthItTakesOff()
    {
        _narrator.Step(LatheStep.Facing(1.25), Default)
            .Should().Be("소재 끝을 1.25 mm 깎아 단면을 정리합니다.");
        _narrator.Summary(LatheStep.Facing(1.25), Default).Should().Be("단면 1.25 mm");
    }

    /// <summary>A straight cut and a taper are the same operation but must not read alike.</summary>
    [Fact]
    public void Turning_TellsAStraightCutFromATaper()
    {
        _narrator.Step(LatheStep.Turning(20, 20, 30), Default)
            .Should().Be("외경을 Ø20에서 Ø20까지 30 mm 깎습니다.");
        _narrator.Step(LatheStep.Turning(20, 16, 30), Default)
            .Should().Be("테이퍼를 냅니다 — Ø20에서 Ø16까지, 30 mm 길이.");
        _narrator.Summary(LatheStep.Turning(20, 20, 30), Default).Should().Be("외경 Ø20, 30 mm");
        _narrator.Summary(LatheStep.Turning(20, 16, 30), Default).Should().Be("외경 Ø20→Ø16, 30 mm");
    }

    /// <summary>A groove that reaches the centre is a parting cut, and is named as one.</summary>
    [Fact]
    public void Grooving_IsAPartingCutWhenItGoesToTheCentre()
    {
        _narrator.Step(LatheStep.Grooving(16, 15, 3), Default).Should().Contain("홈을 파냅니다");
        _narrator.Step(LatheStep.Grooving(0, 15, 3), Default)
            .Should().Be("길이 15 mm 지점에서 절단합니다.");
        _narrator.Summary(LatheStep.Grooving(0, 15, 3), Default).Should().Be("절단 15 mm");
    }

    /// <summary>A thread is named the way it is bought, and says how many passes it is cut in.</summary>
    [Fact]
    public void Threading_NamesTheThreadAndItsPasses()
    {
        _narrator.Step(LatheStep.Threading(16, 1.5, 15, 4), Default)
            .Should().Be("나사를 냅니다 — M16×1.5, 길이 15 mm, 4패스.");
        _narrator.Summary(LatheStep.Threading(16, 1.5, 15, 4), Default).Should().Be("나사 M16×1.5, 15 mm");
    }

    /// <summary>A bore names the hole it starts from and the one it leaves.</summary>
    [Fact]
    public void Boring_NamesBothDiameters()
    {
        _narrator.Step(LatheStep.Boring(10, 14, 25), Default)
            .Should().Be("내경을 넓힙니다 — Ø10에서 Ø14까지, 깊이 25 mm.");
        _narrator.Summary(LatheStep.Boring(10, 14, 25), Default).Should().Be("내경 Ø10→Ø14, 25 mm");
    }

    /// <summary>A move reads as the axes it actually sets, and as no move at all when it sets none.</summary>
    [Fact]
    public void AMove_SaysOnlyTheAxesItSets()
    {
        _narrator.Step(LatheStep.Rapid(44.5, 1.5), Default).Should().Be("급속으로 이동합니다 — X 44.5 · Z 1.5.");
        _narrator.Step(LatheStep.Rapid(null, 2), Default).Should().Be("급속으로 이동합니다 — Z 2.");
        _narrator.Step(LatheStep.Rapid(null, null), Default).Should().Be("급속으로 제자리에 머뭅니다.");
        _narrator.Step(LatheStep.Feed(null, 2), Default).Should().Be("이송 200 mm/min으로 이동합니다 — Z 2.");
    }

    /// <summary>
    /// A spindle start uses its own speed, falls back to the sequence's, and says the direction in the
    /// words the spindle panel uses.
    /// </summary>
    [Fact]
    public void AspindleStart_UsesItsOwnSpeedThenTheSequences()
    {
        _narrator.Step(LatheStep.SpindleOn(900, clockwise: false), Default)
            .Should().Be("스핀들을 900 rpm 역회전으로 돌립니다.");
        _narrator.Step(LatheStep.SpindleOn(), Default)
            .Should().Be("스핀들을 800 rpm 정회전으로 돌립니다.");

        LatheParameters quiet = Default with { SpindleRpm = 0 };
        _narrator.Step(LatheStep.SpindleOn(), quiet).Should().Be("스핀들을 정회전으로 돌립니다.");
        _narrator.Summary(LatheStep.SpindleOn(), quiet).Should().Be("스핀들 정회전");
    }

    /// <summary>The steps between the cuts are said too — a wait, a stop, and a note.</summary>
    [Fact]
    public void TheStepsBetweenTheCuts_AreSaid()
    {
        _narrator.Step(LatheStep.Dwell(1.5), Default).Should().Be("1.5초 멈춥니다.");
        _narrator.Step(LatheStep.SpindleOff(), Default).Should().Be("스핀들을 정지합니다.");
        _narrator.Step(LatheStep.Comment("황삭 끝"), Default).Should().Be("메모 — 황삭 끝");
        _narrator.Step(LatheStep.Comment("  "), Default).Should().Be("메모.");
        _narrator.Summary(LatheStep.Dwell(1.5), Default).Should().Be("대기 1.5초");
    }

    /// <summary>A sequence reads as one line: how many steps, and what the first few do.</summary>
    [Fact]
    public void ASequence_ReadsAsOneLine()
    {
        LatheSequence sequence = new()
        {
            Settings = Default,
            Steps =
            [
                LatheStep.Facing(1),
                LatheStep.Turning(20, 16, 30),
                LatheStep.Threading(16, 1.5, 15, 4),
            ],
        };

        _narrator.Sequence(sequence).Should().Be(
            "3단계 — 단면 1 mm → 외경 Ø20→Ø16, 30 mm → 나사 M16×1.5, 15 mm");

        _narrator.Sequence(LatheSequence.Empty).Should().Be("아직 단계가 없습니다.");
    }

    /// <summary>A long sequence is counted rather than spelled out — the line has to stay one line.</summary>
    [Fact]
    public void ALongSequence_CountsTheStepsItLeavesOut()
    {
        LatheSequence sequence = new()
        {
            Settings = Default,
            Steps = Enumerable.Range(0, 6).Select(_ => LatheStep.Facing(1)).ToArray(),
        };

        _narrator.Sequence(sequence).Should().EndWith("외 2단계");
    }

    /// <summary>The settings line names the bar, the feed, the cut depth and the spindle it runs at.</summary>
    [Fact]
    public void TheSettings_ReadAsOneSetupLine()
    {
        _narrator.Settings(Default).Should().Be("소재 Ø40 · 이송 200 · 절입 1 · 스핀들 800 rpm");

        LatheParameters surface = Default with
        {
            SpindleMode = SpindleSpeedMode.ConstantSurface, SurfaceSpeed = 120, MaxRpm = 2000,
        };

        _narrator.Settings(surface).Should().Be(
            "소재 Ø40 · 이송 200 · 절입 1 · 표면속도 120 m/min · 상한 2000 rpm");
    }
}
