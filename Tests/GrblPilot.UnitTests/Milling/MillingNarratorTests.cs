/*
 * MillingNarratorTests.cs - part of ioSender test library
 *
 * What the console says: the read-back before a cut, the job in one line, and every refusal.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

/// <summary>
/// The narrator's sentences are the operator's interface, so they are asserted exactly — a number that
/// moves or a word that turns into jargon is a UI defect, not a wording preference.
/// </summary>
public class MillingNarratorTests
{
    private readonly MillingNarrator _narrator = new();

    [Fact]
    public void ReadBack_NamesTheToolMaterialAndPasses()
    {
        string text = _narrator.ReadBack(Operation(), MillingMaterial.Aluminium, Advice(), Program());

        text.Should().Contain("6mm 엔드밀")
            .And.Contain("알루미늄")
            .And.Contain("깊이 2mm")
            .And.Contain("한 번에 0.5mm씩 4번")
            .And.Contain("이송 300")
            .And.Contain("회전 8,000")
            .And.Contain("손으로 켜세요")
            .And.Contain("약 1분입니다");
    }

    [Fact]
    public void ReadBack_ProgramSpindle_DoesNotTellTheOperatorToStartIt()
    {
        string text = _narrator.ReadBack(Operation(), MillingMaterial.Aluminium, Advice(), Program(),
            MillingSpindleControl.Program);

        text.Should().NotContain("손으로 켜세요");
        text.Should().Contain("회전 8,000");
    }

    [Fact]
    public void Plan_ListsTheOperationsInCuttingOrder()
    {
        MillingJob job = Job(Operation(MillingOperation.Face), Operation(MillingOperation.Drill));

        _narrator.Plan(job).Should().Be(
            "소재 100×50×20mm, 2개 작업 — 면 다듬기 → 구멍 · 스핀들은 손으로 켭니다.");
    }

    [Fact]
    public void Plan_ProgramSpindle_DoesNotSayManual()
    {
        MillingJob job = Job(Operation(MillingOperation.Face)) with
        {
            SpindleControl = MillingSpindleControl.Program,
        };

        _narrator.Plan(job).Should().NotContain("손으로");
    }

    [Fact]
    public void Summary_CountsOperationsLevelsAndTools()
    {
        _narrator.Summary(Program(operations: 2, toolChanges: 1))
            .Should().Be("2개 작업 · 4단계, 공구 2번 · 약 1분");
    }

    [Fact]
    public void Explain_Origin_NamesTheMissingAxes()
    {
        _narrator.Explain(MillingSafetyIssue.Blocking(MillingSafetyGate.Origin,
                MillingSafetyRemedy.SetOrigin, "X Y"))
            .Should().Be("원점이 아직 없습니다 — X Y. 메인 화면의 '0으로'로 원점을 잡으세요.");
    }

    [Fact]
    public void Explain_Envelope_NamesTheAxisAndTheShortfall()
    {
        _narrator.Explain(MillingSafetyIssue.Blocking(MillingSafetyGate.Envelope,
                MillingSafetyRemedy.MoveStock, "X", 18))
            .Should().Be("X가 기계 행정을 18mm 넘습니다. 소재를 옮기거나 크기를 줄이세요.");
    }

    [Fact]
    public void Explain_ToolHeight_NamesTheDistance()
    {
        _narrator.Explain(MillingSafetyIssue.Blocking(MillingSafetyGate.ToolHeight,
                MillingSafetyRemedy.RaiseTool, "Z", 3))
            .Should().Be("공구가 소재보다 3mm 아래에 있습니다. Z를 올린 뒤 시작하세요.");
    }

    [Fact]
    public void Explain_AirRun_SaysWhatToDoFirst()
    {
        _narrator.Explain(MillingSafetyIssue.Blocking(MillingSafetyGate.AirRun,
                MillingSafetyRemedy.RunAir))
            .Should().Be("이 작업은 아직 공중 주행하지 않았습니다. 공중 주행을 먼저 하세요.");
    }

    [Fact]
    public void Explain_ToolChange_AsksForConfirmation()
    {
        _narrator.Explain(MillingSafetyIssue.Blocking(MillingSafetyGate.ToolChange,
                MillingSafetyRemedy.ChangeTool))
            .Should().Be("지금 꽂힌 공구가 작업의 공구와 다릅니다. 공구를 맞추거나 화면의 지름을 고치세요.");
    }

    [Fact]
    public void Explain_Spindle_SaysWhetherToStartOrStopIt()
    {
        _narrator.Explain(MillingSafetyIssue.Blocking(MillingSafetyGate.Spindle,
                MillingSafetyRemedy.ConfirmSpindle))
            .Should().Be("스핀들을 켜고 '스핀들을 켜고 확인했습니다'에 표시하세요.");

        _narrator.Explain(MillingSafetyIssue.Warning(MillingSafetyGate.Spindle,
                MillingSafetyRemedy.TurnOffSpindle))
            .Should().Be("공중 주행 전에 스핀들을 끄세요.");
    }

    [Fact]
    public void Explain_Job_NamesTheValueToChange()
    {
        _narrator.Explain(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                MillingSafetyRemedy.ReduceDepth, amount: 5))
            .Should().Be("깊이가 5mm 더 깊습니다. 깊이를 줄이세요.");

        _narrator.Explain(MillingSafetyIssue.Blocking(MillingSafetyGate.Job,
                MillingSafetyRemedy.ChangeTool))
            .Should().Be("이 공구로는 파낼 수 없습니다. 더 작은 공구로 바꾸세요.");
    }

    // ── Fixtures ────────────────────────────────────────

    private static MillingOperationSpec Operation(MillingOperation operation = MillingOperation.Face) => new()
    {
        Operation = operation,
        Tool = new MillingTool { Kind = MillingToolKind.EndMill, Diameter = 6 },
        Parameters = new MillingParameters { Width = 100, Height = 50, Depth = 2, ToolDiameter = 6 },
    };

    private static MillingAdvice Advice() => new()
    {
        Tool = new MillingTool { Kind = MillingToolKind.EndMill, Diameter = 6 },
        Preset = new MillingFeedPreset
        {
            Material = MillingMaterial.Aluminium,
            SpindleRpm = 8000,
            FeedRate = 300,
            PlungeFeedRate = 100,
            StepDown = 0.5,
            StepOverPercent = 45,
        },
        StepDown = 0.5,
        FeedRate = 300,
        PlungeFeedRate = 100,
        SpindleRpm = 8000,
        StepOverPercent = 45,
        PeckDepth = 3,
        Passes = 4,
    };

    private static MillingProgram Program(int operations = 1, int toolChanges = 0) =>
        MillingProgram.Valid(["(test)", "G1 X10 F300"], 4, 2, operations, toolChanges);

    private static MillingJob Job(params MillingOperationSpec[] operations) => new()
    {
        Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
        Operations = operations,
    };
}
