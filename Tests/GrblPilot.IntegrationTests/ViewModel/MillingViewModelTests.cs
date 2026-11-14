/*
 * MillingViewModelTests.cs - part of GrblPilot integration tests
 *
 * The milling screen over the real protocol and the real job runner: the numbers that build the job, the
 * recommendation, the picture of every operation, the safety gate, and the air run above the stock.
 *
 * v0.03 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Milling;
using GrblPilot.Core.Protocol;
using GrblPilot.IntegrationTests.Mocks;
using GrblPilot.UI.Features.Milling;
using GrblPilot.UI.Services;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The milling screen against the real protocol and the real job runner: the numbers it is handed, the
/// job they add up to, the gate in front of the run, and the program the load hands on.
/// </summary>
/// <remarks>
/// The stream answers every line the way a ready controller does, so "what the machine did" is read from
/// the lines it was sent and from the program the runner holds — the same two places the app itself
/// looks. Nothing here touches a socket or a window.
/// </remarks>
public sealed class MillingViewModelTests : IDisposable
{
    private readonly MockCommunicationStream _stream = new() { AutoRespond = true };
    private readonly IControllerProtocol _controller;
    private readonly MachineState _machine = new();
    private readonly JobRunner _runner;
    private readonly MillingViewModel _screen;

    public MillingViewModelTests()
    {
        _controller = new GrblProtocol(_stream);
        _runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromSeconds(5)));

        // A 300 × 300 × 100 router, standing with its top face 30 mm below the machine's origin.
        _machine.SetMaxTravel(new Point6D { X = 300, Y = 300, Z = -100 });

        _screen = new MillingViewModel(
            new MillingAdvisor(new MillingLibrary()),
            new MillingProgramGenerator(),
            new MillingPreviewBuilder(),
            new MillingNarrator(),
            _runner,
            _machine,
            dispatcher: new ImmediateUiDispatcher());
    }

    public void Dispose() => _stream.Dispose();

    // ── The page as it opens ────────────────────────────

    [Fact]
    public void TheScreen_OpensOnFacing_WithAProgramAndNoJob()
    {
        _screen.Operation.Should().Be(MillingOperation.Face, "facing is what a job starts with");
        _screen.IsFace.Should().BeTrue();
        _screen.NeedsStepOver.Should().BeTrue("a facing pass steps over between passes");
        _screen.NeedsPeck.Should().BeFalse("only a drilling pecks");

        _screen.HasJob.Should().BeFalse();
        _screen.Entries.Should().BeEmpty();
        _screen.CanLoad.Should().BeFalse("nothing has been added to the job yet");
        _screen.CanAddOperation.Should().BeTrue();
        _screen.Error.Should().BeEmpty();
        _screen.Summary.Should().NotBeNullOrWhiteSpace("the operator sees what the program will do");
        _screen.Program.Should().Contain("G21").And.Contain("M30");
    }

    /// <summary>
    /// The picture and the program are the promise: what is on screen is what will run. Changing a number
    /// has to rebuild both, or the operator approves one cut and makes another.
    /// </summary>
    [Fact]
    public void ChangingANumber_RebuildsThePictureAndTheProgram()
    {
        string before = _screen.Program;

        _screen.Width = 20;

        _screen.Program.Should().NotBe(before);
        _screen.Program.Should().Contain("face 20x50", "the width is in the program's own description");
        _screen.Preview.IsValid.Should().BeTrue();
        _screen.Preview.Dimensions.Single(d => d.Field == MillingField.Width).Value.Should().Be(20);
    }

    /// <summary>
    /// The picture is a series of depth levels, and the sizes are edited where the drawing shows them:
    /// each box sits on the dimension line the preview drew for its parameter.
    /// </summary>
    [Fact]
    public void ThePicture_IsASeriesOfLevels_WithABoxOnEverySizeItDraws()
    {
        _screen.Preview.IsValid.Should().BeTrue();
        _screen.Preview.Stages[0].Kind.Should().Be(MillingStageKind.Stock);
        _screen.Steps.Should().HaveCount(_screen.Preview.Stages.Count);
        _screen.Steps[0].Number.Should().Be(1, "the steps are counted from one");
        _screen.Steps[^1].Index.Should().Be(_screen.LastStepIndex, "the last step is the finished work");

        _screen.DimensionFields.Single(f => f.Field == MillingField.Width).IsPlaced.Should().BeTrue();
        _screen.DimensionFields.Single(f => f.Field == MillingField.Height).IsPlaced.Should().BeTrue();
        _screen.DimensionFields.Single(f => f.Field == MillingField.Depth).IsPlaced.Should().BeTrue();
        _screen.DimensionFields.Single(f => f.Field == MillingField.Diameter).IsPlaced.Should().BeFalse(
            "a facing pass has no hole to measure");

        // A box edits the parameter it sits on, and the screen rebuilds from it.
        _screen.DimensionFields.Single(f => f.Field == MillingField.Width).Value = "42";

        _screen.Width.Should().Be(42);
        _screen.Program.Should().Contain("face 42x50");
    }

    /// <summary>
    /// The operation decides which numbers the drawing asks for, and the starting sizes come from the
    /// stock rather than from the operation the screen was last on.
    /// </summary>
    [Fact]
    public void ChoosingAnOperation_ChangesTheMeasurementsAndTheStartingSizes()
    {
        _screen.SelectOperationCommand.Execute("CircularPocket");

        _screen.Operation.Should().Be(MillingOperation.CircularPocket);
        _screen.IsCircularPocket.Should().BeTrue();
        _screen.Diameter.Should().Be(25, "half the stock is a hole the 6 mm cutter can open");
        _screen.Program.Should().Contain("round pocket").And.Contain("G2", "a hole is bored with arcs");
        _screen.DimensionFields.Single(f => f.Field == MillingField.Diameter).IsPlaced.Should().BeTrue();

        _screen.SelectOperationCommand.Execute("Slot");

        _screen.IsSlot.Should().BeTrue();
        _screen.NeedsStepOver.Should().BeFalse("a slot is one straight cut, with nothing to step over");
        _screen.Program.Should().Contain("slot 50 long");
        _screen.DimensionFields.Single(f => f.Field == MillingField.SlotLength).IsPlaced.Should().BeTrue();
        _screen.DimensionFields.Single(f => f.Field == MillingField.Width).IsPlaced.Should().BeFalse();
    }

    [Fact]
    public void SelectingSomethingThatIsNotAnOperation_LeavesTheScreenAlone()
    {
        string before = _screen.Program;

        _screen.SelectOperationCommand.Execute("Nonsense");
        _screen.SelectOperationCommand.Execute("-1");
        _screen.SelectOperationCommand.Execute(null);

        _screen.Operation.Should().Be(MillingOperation.Face);
        _screen.Program.Should().Be(before);
    }

    // ── The job ─────────────────────────────────────────

    /// <summary>
    /// The operations accumulate: adding one puts it in the job, the program covers all of them, and the
    /// picture is the block with every one of them on it — not one picture per operation to add up.
    /// </summary>
    [Fact]
    public void AddingOperations_BuildsOneJob_AndOnePictureOfAllOfThem()
    {
        _screen.AddOperationCommand.Execute(null);
        _screen.SelectOperationCommand.Execute("CircularPocket");
        _screen.AddOperationCommand.Execute(null);

        _screen.HasJob.Should().BeTrue();
        _screen.Entries.Should().HaveCount(2);
        _screen.Entries.Select(entry => entry.Number).Should().Equal(1, 2);
        _screen.Entries[1].Text.Should().Contain("6");

        _screen.Program.Should().Contain("face 100x50").And.Contain("round pocket");
        _screen.JobPreview.Features.Should().HaveCount(2, "one outline per operation, in cutting order");
        _screen.PlanText.Should().Contain("2개 작업");
    }

    [Fact]
    public void RepeatingAndRemovingOperations_KeepsTheListAndTheProgramInStep()
    {
        _screen.AddOperationCommand.Execute(null);
        _screen.SelectOperationCommand.Execute("Slot");
        _screen.AddOperationCommand.Execute(null);
        _screen.Entries.Should().HaveCount(2);

        _screen.RepeatOperationCommand.Execute(null);
        _screen.Entries.Should().HaveCount(3);

        _screen.RemoveOperationCommand.Execute(0);
        _screen.Entries.Should().HaveCount(2);
        _screen.Entries.Select(entry => entry.Number).Should().Equal(1, 2);
        _screen.Program.Should().NotContain("face 100x50", "the facing pass was taken back out");

        _screen.ClearJobCommand.Execute(null);
        _screen.HasJob.Should().BeFalse();
        _screen.Entries.Should().BeEmpty();
        _screen.CanLoad.Should().BeFalse();
    }

    [Fact]
    public void ImpossibleParameters_AreRefusedRatherThanAdded()
    {
        _screen.SelectOperationCommand.Execute("CircularPocket");
        _screen.ToolDiameter = 6;
        _screen.Diameter = 5;

        _screen.CanAddOperation.Should().BeFalse();
        _screen.Error.Should().NotBeEmpty("the screen says why, in the operator's own language");
        _screen.Preview.IsValid.Should().BeFalse("the picture is refused with the program");
        _screen.AddOperationCommand.CanExecute(null).Should().BeFalse();

        _screen.Diameter = 20;

        _screen.CanAddOperation.Should().BeTrue();
        _screen.Error.Should().BeEmpty();
        _screen.Preview.IsValid.Should().BeTrue();
    }

    // ── The recommendation ──────────────────────────────

    /// <summary>
    /// The recommendation is written into the numbers on screen, and said back in a sentence — the screen
    /// has no separate "apply": the buttons and the sentence describe what is about to be cut.
    /// </summary>
    [Fact]
    public void TheRecommendation_FillsTheNumbers_AndSaysWhatItDid()
    {
        _screen.SelectMaterialCommand.Execute("Wood");

        _screen.RecommendCommand.Execute(null);

        _screen.HasAdvice.Should().BeTrue();
        _screen.AdviceText.Should().Contain("목재").And.Contain("한 번에");
        _screen.StepDown.Should().BeGreaterThan(0);
        _screen.Feed.Should().BeGreaterThan(300, "wood is cut faster than the shipped aluminium default");
        _screen.SlowerCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void Slower_TakesTheCutDown_AndChangingANumberRetiresTheAdvice()
    {
        _screen.RecommendCommand.Execute(null);
        double advised = _screen.Feed;

        _screen.SlowerCommand.Execute(null);

        _screen.Feed.Should().BeLessThan(advised);

        _screen.Feed = 250;
        _screen.HasAdvice.Should().BeFalse("the sentence no longer describes the numbers on screen");
        _screen.SlowerCommand.CanExecute(null).Should().BeFalse();
    }

    // ── The gate and the air run ────────────────────────

    /// <summary>
    /// Nothing runs without a zero: the gate is read off the controller's own work zero, and the screen
    /// says which axis is missing instead of offering a start it would refuse.
    /// </summary>
    [Fact]
    public void WithoutAWorkZero_NothingIsOffered()
    {
        _screen.AddOperationCommand.Execute(null);

        _screen.SafetyClear.Should().BeFalse();
        _screen.SafetyIssues.Should().Contain(text => text.Contains("원점"));
        _screen.CanStartAirRun.Should().BeFalse();
        _screen.CanLoad.Should().BeFalse();
        _screen.StartAirRunCommand.CanExecute(null).Should().BeFalse();
    }

    /// <summary>
    /// The air run is the job's own paths lifted above the stock, through the one runner the rest of the
    /// app uses; the load is refused until it has been done and the spindle confirmed, then hands the
    /// job's program on without the machine moving.
    /// </summary>
    [Fact]
    public async Task TheAirRun_TracesTheJobAboveTheStock_ThenTheProgramCanBeLoaded()
    {
        SetWorkZero();
        _screen.AddOperationCommand.Execute(null);

        _screen.Width = 20;
        _screen.CanStartAirRun.Should().BeTrue($"the gate must be clear\n{Describe()}");

        _screen.StartAirRunCommand.Execute(null);
        await _screen.ActiveRun!;

        _screen.AirRunDone.Should().BeTrue("a finished trace is what the load waits for");
        _screen.RunState.Should().Be(MillingRunState.Waiting);
        _screen.Status.Should().Contain("공중 주행 끝");

        IReadOnlyList<string> traced = _runner.Lines.ToList();
        _runner.ProgramName.Should().Contain("Air run",
            "the job bar names what was sent; the test has no localization service, so the fallback shows");
        traced.Should().Contain(line => line.StartsWith("G1 Z10", StringComparison.Ordinal),
            "the deepest pass runs ten millimetres above the stock's top");
        traced.Should().NotContain(line => line == "M3" || line.StartsWith("M3 ", StringComparison.Ordinal),
            "the traced program must not start the cutter");

        _screen.CanLoad.Should().BeFalse("the spindle has not been confirmed");

        _screen.SpindleConfirmed = true;
        _screen.CanLoad.Should().BeTrue($"the gate must be clear\n{Describe()}");

        _screen.LoadIntoJobCommand.Execute(null);

        _runner.ProgramName.Should().Contain("Facing", "the job bar names what is loaded");
        _runner.Lines.Should().Contain("M30").And.Contain(line => line.StartsWith("G1 Z-2", StringComparison.Ordinal));
        _runner.State.Should().Be(JobState.Idle, "loading is not starting: the machine has not moved");
        _screen.Status.Should().NotBeEmpty("the screen says where the program went");
    }

    /// <summary>
    /// A trace belongs to the job it was made on: change a number afterwards and the screen says the
    /// trace no longer counts, rather than letting an old trace open the load for a new job.
    /// </summary>
    [Fact]
    public async Task EditingAfterTheAirRun_MakesTheTraceStale()
    {
        SetWorkZero();
        _screen.AddOperationCommand.Execute(null);
        _screen.StartAirRunCommand.Execute(null);
        await _screen.ActiveRun!;
        _screen.SpindleConfirmed = true;

        _screen.Width = 42;

        _screen.AirRunDone.Should().BeFalse();
        _screen.CanLoad.Should().BeFalse();
        _screen.CanStartAirRun.Should().BeTrue("the job can simply be traced again");
    }

    /// <summary>
    /// A setup that runs past the machine is refused before anything is sent, with the check's own
    /// sentence — the operator is told which axis and by how much.
    /// </summary>
    [Fact]
    public void ASetupThatDoesNotFitTheMachine_IsRefused_AndNothingIsRun()
    {
        SetWorkZero();
        _machine.SetMaxTravel(new Point6D { X = 60, Y = 60, Z = -100 });

        _screen.AddOperationCommand.Execute(null);
        _screen.CanStartAirRun.Should().BeFalse();
        _screen.SafetyIssues.Should().Contain(text => text.Contains("행정"));

        _screen.StartAirRunCommand.Execute(null);

        _screen.ActiveRun.Should().BeNull();
        _stream.SentCommands.Should().BeEmpty("nothing is sent for a move the checks refused");
        _screen.AirRunDone.Should().BeFalse();
    }

    [Fact]
    public async Task PausingHoldsTheFeed_ResumingCarriesOn_AndStoppingEndsTheRun()
    {
        SetWorkZero();
        _screen.AddOperationCommand.Execute(null);

        _stream.AutoRespond = false;
        _screen.StartAirRunCommand.Execute(null);
        _screen.RunState.Should().Be(MillingRunState.AirRun);

        await _screen.PauseRunCommand.ExecuteAsync(null);
        _screen.RunState.Should().Be(MillingRunState.Paused);
        _stream.SentCommands.Should().Contain("0x82", "a pause is a feed hold");

        // The line that was in flight when the feed was held still needs its acknowledgement, or the
        // controller would look silent rather than held.
        _stream.SimulateResponse("ok");

        await _screen.ResumeRunCommand.ExecuteAsync(null);
        _screen.RunState.Should().Be(MillingRunState.AirRun);
        _stream.SentCommands.Should().Contain("0x81", "carrying on is a cycle start");

        await _screen.StopRunCommand.ExecuteAsync(null);
        await _screen.ActiveRun!;

        _screen.RunState.Should().Be(MillingRunState.Waiting);
        _stream.SentCommands.Should().Contain("0x18", "stopping is a soft reset");
        _screen.AirRunDone.Should().BeFalse("a stopped trace proves nothing");
    }

    // ── Fixtures ────────────────────────────────────────

    /// <summary>
    /// Puts the corner of a 100 × 50 block at machine X20 Y20 with its top face 30 mm down: what the
    /// controller reports once the operator has zeroed the stock on the main screen.
    /// </summary>
    private void SetWorkZero()
    {
        _machine.SetMachinePosition(new Point6D { X = 20, Y = 20, Z = -30 });
        _machine.SetG92Offset(new Point6D { X = 20, Y = 20, Z = -30 });
    }

    /// <summary>What the gate read, for a failure that has to say why.</summary>
    private string Describe() =>
        "issues: " + string.Join(" | ", _screen.SafetyIssues);
}
