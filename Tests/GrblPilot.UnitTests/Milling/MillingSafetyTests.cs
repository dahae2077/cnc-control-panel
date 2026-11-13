/*
 * MillingSafetyTests.cs - part of ioSender test library
 *
 * The gates between the console and a move: the box a job travels in, and every reason it may not start.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Milling;

namespace GrblPilot.UnitTests.Milling;

/// <summary>
/// The safety checks: the envelope is the box the program will travel, and each gate names the axis,
/// the distance and the fix the console needs for its sentence.
/// </summary>
public class MillingSafetyTests
{
    // ── The box the tool centre travels ─────────────────

    [Fact]
    public void FaceEnvelope_ReachesHalfAToolPastEveryEdge()
    {
        MillingEnvelope envelope = MillingSafety.EnvelopeOf(Job(Face()));

        envelope.MinX.Should().Be(-3);
        envelope.MaxX.Should().Be(103);
        envelope.MinY.Should().Be(-3);
        envelope.MaxY.Should().Be(53);
        envelope.MinZ.Should().Be(-2);
        envelope.MaxZ.Should().Be(5, "the safe height above the stock is part of the travel");
    }

    [Fact]
    public void RectangularPocketEnvelope_StaysInsideTheWalls()
    {
        MillingEnvelope envelope = MillingSafety.EnvelopeOf(
            Job(Spec(MillingOperation.RectangularPocket)));

        envelope.MinX.Should().Be(3);
        envelope.MaxX.Should().Be(97);
        envelope.MinY.Should().Be(3);
        envelope.MaxY.Should().Be(47);
    }

    [Fact]
    public void CircularPocketEnvelope_IsTheToolCentreAtTheWall()
    {
        MillingEnvelope envelope = MillingSafety.EnvelopeOf(
            Job(Spec(MillingOperation.CircularPocket, diameter: 20)));

        envelope.MinX.Should().Be(-7);
        envelope.MaxX.Should().Be(7);
        envelope.MinY.Should().Be(-7);
        envelope.MaxY.Should().Be(7);
    }

    [Fact]
    public void ContourEnvelope_GoesRoundTheOutside()
    {
        MillingEnvelope envelope = MillingSafety.EnvelopeOf(Job(Spec(MillingOperation.Contour)));

        envelope.MinX.Should().Be(-3);
        envelope.MaxX.Should().Be(103);
        envelope.MinY.Should().Be(-3);
        envelope.MaxY.Should().Be(53);
    }

    [Fact]
    public void SlotAndDrill_StayOnTheirLine()
    {
        MillingEnvelope slot = MillingSafety.EnvelopeOf(
            Job(Spec(MillingOperation.Slot, slot: 30)));

        slot.MinX.Should().Be(0);
        slot.MaxX.Should().Be(30);
        slot.MinY.Should().Be(0);
        slot.MaxY.Should().Be(0);

        MillingEnvelope drill = MillingSafety.EnvelopeOf(
            Job(Spec(MillingOperation.Drill, diameter: 6)));

        drill.MinX.Should().Be(0);
        drill.MaxX.Should().Be(0);
        drill.MinZ.Should().Be(-2);
    }

    // ── The gates ───────────────────────────────────────

    [Fact]
    public void ReadyJob_HasNoBlockingIssue()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Face())), MillingSafetyPhase.Cut);

        report.CanStart.Should().BeTrue();
        report.Blocking.Should().BeEmpty();
    }

    [Fact]
    public void MissingOrigin_NamesTheMissingAxes()
    {
        MillingSafetyContext context = Context(Job(Face())) with
        {
            Origin = new MillingOriginState { XSet = true },
        };

        MillingSafetyReport report = MillingSafety.Evaluate(context, MillingSafetyPhase.Cut);

        report.CanStart.Should().BeFalse();
        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Origin
            && issue.Remedy == MillingSafetyRemedy.SetOrigin
            && issue.Axis == "Y Z");
    }

    [Fact]
    public void EnvelopeOutsideTravel_ReportsHowShortItIs()
    {
        var travel = new MillingTravel { X = 100, Y = 300, Z = 100 };

        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Face()), travel: travel), MillingSafetyPhase.Cut);

        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Envelope
            && issue.Axis == "X"
            && Math.Abs(issue.AmountMm - 18) < 1e-9);
    }

    [Fact]
    public void ZeroOutsideTravel_IsRefused()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Face()), zeroZ: 200), MillingSafetyPhase.Cut);

        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.ZeroPlausible
            && issue.Axis == "Z"
            && Math.Abs(issue.AmountMm - 100) < 1e-9);
    }

    [Fact]
    public void ToolBelowTheStock_IsRefusedWithTheDistance()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Face()), currentZ: -3), MillingSafetyPhase.Cut);

        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.ToolHeight
            && issue.Axis == "Z"
            && Math.Abs(issue.AmountMm - 3) < 1e-9);
    }

    [Fact]
    public void CutWithoutAnAirRun_IsRefusedButTheAirRunItselfIsNot()
    {
        MillingSafetyContext context = Context(Job(Face()), airRunDone: false);

        MillingSafety.Evaluate(context, MillingSafetyPhase.Cut).Blocking
            .Should().Contain(issue => issue.Gate == MillingSafetyGate.AirRun
                && issue.Remedy == MillingSafetyRemedy.RunAir);

        MillingSafety.Evaluate(context, MillingSafetyPhase.AirRun).Blocking
            .Should().NotContain(issue => issue.Gate == MillingSafetyGate.AirRun);
    }

    [Fact]
    public void ManualSpindle_MustBeConfirmedBeforeTheCut()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Face()), spindleOn: false), MillingSafetyPhase.Cut);

        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Spindle
            && issue.Remedy == MillingSafetyRemedy.ConfirmSpindle);
    }

    [Fact]
    public void ProgramSpindle_NeedsAnRpmBeforeTheCut()
    {
        MillingJob job = Job(Face()) with { SpindleControl = MillingSpindleControl.Program };

        MillingSafety.Evaluate(Context(job), MillingSafetyPhase.Cut).Blocking
            .Should().Contain(issue => issue.Gate == MillingSafetyGate.Spindle);

        MillingJob ready = Job(Face(spindleRpm: 8000)) with
        {
            SpindleControl = MillingSpindleControl.Program,
        };

        MillingSafety.Evaluate(Context(ready), MillingSafetyPhase.Cut).Blocking
            .Should().NotContain(issue => issue.Gate == MillingSafetyGate.Spindle);
    }

    [Fact]
    public void SpindleLeftOnForTheAirRun_IsOnlyAWarning()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Face())), MillingSafetyPhase.AirRun);

        report.CanStart.Should().BeTrue("a running spindle does not stop the air run");
        report.Issues.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Spindle
            && issue.Severity == MillingSafetySeverity.Warning
            && issue.Remedy == MillingSafetyRemedy.TurnOffSpindle);
    }

    [Fact]
    public void MountedToolDifferentFromTheJob_IsRefused()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Face()), mounted: Tool(4)), MillingSafetyPhase.Cut);

        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.ToolChange
            && issue.Remedy == MillingSafetyRemedy.ChangeTool);
    }

    [Fact]
    public void ToolWiderThanThePocket_IsRefused()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Spec(MillingOperation.RectangularPocket, width: 4, height: 50))),
            MillingSafetyPhase.Cut);

        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Job
            && issue.Remedy == MillingSafetyRemedy.ChangeTool);
    }

    [Fact]
    public void DepthDeeperThanTheStock_IsRefused()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job(Face(depth: 25))), MillingSafetyPhase.Cut);

        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Job
            && issue.Remedy == MillingSafetyRemedy.ReduceDepth);
    }

    [Fact]
    public void EmptyJob_IsRefused()
    {
        MillingSafetyReport report = MillingSafety.Evaluate(
            Context(Job()), MillingSafetyPhase.Cut);

        report.Blocking.Should().Contain(issue =>
            issue.Gate == MillingSafetyGate.Job
            && issue.Remedy == MillingSafetyRemedy.FixJob);
    }

    // ── Fixtures ────────────────────────────────────────

    private static MillingTool Tool(double diameter = 6) => new()
    {
        Kind = MillingToolKind.EndMill,
        Diameter = diameter,
    };

    private static MillingOperationSpec Face(double depth = 2, double spindleRpm = 0) => new()
    {
        Operation = MillingOperation.Face,
        Tool = Tool(),
        Parameters = new MillingParameters
        {
            Width = 100,
            Height = 50,
            Depth = depth,
            ToolDiameter = 6,
            StepDown = 1,
            FeedRate = 300,
            PlungeFeedRate = 100,
            StepOverPercent = 50,
            SpindleRpm = spindleRpm,
        },
    };

    private static MillingOperationSpec Spec(MillingOperation operation, double width = 100,
                                             double height = 50, double diameter = 20,
                                             double slot = 30, double depth = 2) => new()
    {
        Operation = operation,
        Tool = Tool(),
        Parameters = new MillingParameters
        {
            Width = width,
            Height = height,
            Diameter = diameter,
            SlotLength = slot,
            Depth = depth,
            ToolDiameter = 6,
            StepDown = 1,
            FeedRate = 300,
            PlungeFeedRate = 100,
            StepOverPercent = 50,
        },
    };

    private static MillingJob Job(params MillingOperationSpec[] operations) => new()
    {
        Stock = new MillingStock { Width = 100, Height = 50, Thickness = 20 },
        Operations = operations,
    };

    private static MillingSafetyContext Context(MillingJob job, bool airRunDone = true,
                                                bool spindleOn = true, MillingTool? mounted = null,
                                                double currentZ = 10, double zeroZ = 20,
                                                MillingTravel? travel = null) => new()
    {
        Job = job,
        Travel = travel ?? new MillingTravel { X = 300, Y = 300, Z = 100 },
        Origin = new MillingOriginState { XSet = true, YSet = true, ZSet = true },
        WorkZero = new MillingPosition(10, 10, zeroZ),
        Current = new MillingPosition(0, 0, currentZ),
        AirRunDone = airRunDone,
        SpindleOn = spindleOn,
        MountedTool = mounted ?? (job.Operations.Count > 0 ? job.Operations[0].Tool : null),
    };
}
