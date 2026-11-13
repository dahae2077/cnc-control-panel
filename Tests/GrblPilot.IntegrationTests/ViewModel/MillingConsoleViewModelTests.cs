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
/// The milling console over the real protocol and the real job runner: the eight-step conversation, the
/// zero and the jogs it sends, the air run above the stock, and the cut.
/// </summary>
/// <remarks>
/// The stream answers every line the way a ready controller does, so "what the machine did" is read from
/// the lines it was sent and from the program the runner holds — the same two places the app itself
/// looks. Nothing here touches a socket or a window.
/// </remarks>
public sealed class MillingConsoleViewModelTests : IDisposable
{
    private readonly MockCommunicationStream _stream = new() { AutoRespond = true };
    private readonly IControllerProtocol _controller;
    private readonly MachineState _machine = new();
    private readonly JobRunner _runner;
    private readonly MillingConsoleViewModel _console;

    public MillingConsoleViewModelTests()
    {
        _controller = new GrblProtocol(_stream);
        _runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromSeconds(5)));

        // A 300 × 300 × 100 router standing with the stock's corner at X20 Y20 and its top face 30 mm
        // below the machine's origin — the places the safety checks measure against.
        _machine.SetMaxTravel(new Point6D { X = 300, Y = 300, Z = -100 });
        _machine.SetMachinePosition(new Point6D { X = 20, Y = 20, Z = -30 });

        _console = new MillingConsoleViewModel(
            new MillingAdvisor(new MillingLibrary()),
            new MillingProgramGenerator(),
            new MillingPreviewBuilder(),
            new MillingNarrator(),
            new MillingLibrary(),
            _runner,
            _controller,
            _machine,
            dispatcher: new ImmediateUiDispatcher());
    }

    public void Dispose() => _stream.Dispose();

    // ── ① The console opens on the stock ────────────────

    [Fact]
    public void TheConsole_AsksForTheStockFirst_WithTheRecommendedAnswerFirst()
    {
        _console.Step.Should().Be(MillingConsoleStep.Stock);
        _console.StepIndex.Should().Be(0);
        _console.StepNames.Should().HaveCount(8);
        _console.Question.Should().Contain("소재");
        _console.Choices.Select(choice => choice.Key)
            .Should().Equal("stock:recommended", "stock:last", "stock:custom");
        _console.Job.Stock.Width.Should().Be(100);
    }

    [Fact]
    public void AStockTypedOnTheKeypad_IsSaidBack_AndTheTalkMovesOnToTheTool()
    {
        _console.EnterStock(120, 80, 15);

        _console.Stock.Width.Should().Be(120);
        _console.Stock.Height.Should().Be(80);
        _console.Stock.Thickness.Should().Be(15);
        _console.Step.Should().Be(MillingConsoleStep.Tool);
        _console.Lines.Should().Contain(line => line.Text.Contains("가로 120"));
    }

    /// <summary>
    /// The answers are keys, and only the keys on offer are taken: a press meant for one question can
    /// never be read by another.
    /// </summary>
    [Fact]
    public async Task AnAnswerThatIsNotOnOffer_ChangesNothing()
    {
        await _console.AnswerAsync("cut:start");
        await _console.AnswerAsync("origin:z");

        _console.Step.Should().Be(MillingConsoleStep.Stock);
        _stream.SentCommands.Should().BeEmpty("nothing was sent for an answer the console did not ask for");
    }

    // ── ③ The zero ──────────────────────────────────────

    [Fact]
    public async Task TheConsole_DoesNotOfferZ0_UntilX0Y0HasBeenSet()
    {
        await WalkToOriginAsync();

        _console.Prompt.Should().Be(MillingPrompt.Origin);
        _console.Choices.Select(choice => choice.Key).Should().Equal("origin:xy", "jog:10", "jog:1");

        await _console.AnswerAsync("origin:xy");

        _console.Prompt.Should().Be(MillingPrompt.OriginZ);
        _console.Choices.Select(choice => choice.Key)
            .Should().Equal("origin:z", "jog:10", "jog:1");
        _stream.SentCommands.Should().Contain("G10 L20 P0 X0 Y0");
    }

    /// <summary>
    /// Z0 is set where the tool is, then checked by a slow move up ten and down one: the check is what
    /// proves the zero is on the top face rather than below the machine's reach.
    /// </summary>
    [Fact]
    public async Task SettingZ0_SendsTheZero_ThenTheCheckMove()
    {
        await WalkToOriginAsync();
        await _console.AnswerAsync("origin:xy");
        await _console.AnswerAsync("origin:z");

        _console.Origin.IsSet.Should().BeTrue();
        _stream.SentCommands.Should().Contain("G10 L20 P0 Z0");
        _stream.SentCommands.Should().Contain("$J=G91 Z10.000 F100");
        _stream.SentCommands.Should().Contain("$J=G91 Z-1.000 F100");
        _console.Step.Should().Be(MillingConsoleStep.Shape);
    }

    // ── ⑥ The air run, ⑦ the cut ────────────────────────

    /// <summary>
    /// The whole conversation, with the recommended answer at every step: the air run is the job's own
    /// paths lifted above the stock, and the cut is the job's program — loaded through the one runner
    /// the rest of the app uses.
    /// </summary>
    [Fact]
    public async Task TheEightSteps_WalkToTheAirRun_ThenToTheCut()
    {
        await WalkToAirRunAsync();

        _console.Step.Should().Be(MillingConsoleStep.AirRun);
        _console.Job.Operations.Should().HaveCount(1);
        _console.Job.Operations[0].Operation.Should().Be(MillingOperation.Face);
        _console.Preview.IsValid.Should().BeTrue("the drawing column shows the job as it stands");

        await _console.AnswerAsync("air-run:start");
        await _console.ActiveRun!;

        _console.AirRunDone.Should().BeTrue();
        _console.Step.Should().Be(MillingConsoleStep.Cut);

        IReadOnlyList<string> traced = _runner.Lines.ToList();
        _runner.ProgramName.Should().Contain("헛돌리기");
        traced.Should().Contain(line => line.StartsWith("G1 Z10", StringComparison.Ordinal),
            "the deepest pass runs ten millimetres above the stock's top");
        traced.Should().NotContain(line => line == "M3" || line.StartsWith("M3 ", StringComparison.Ordinal),
            "the traced program must not start the cutter");

        _console.Lines.Should().Contain(line => line.Text.Contains("헛돌리기 끝"));

        await _console.AnswerAsync("spindle:on");
        await _console.AnswerAsync("cut:start");
        await _console.ActiveRun!;

        _console.Step.Should().Be(MillingConsoleStep.Finish);
        _runner.State.Should().Be(JobState.Completed);
        _runner.ProgramName.Should().Contain("면 다듬기");
        _runner.Lines.Should().Contain("M30");
        _runner.Lines.Should().Contain(line => line.StartsWith("G1 Z-2", StringComparison.Ordinal),
            "the cut goes to the depth the operator read back");

        _console.Lines.Should().Contain(line => line.Text.Contains("끝났습니다"));
        _stream.SentCommands.Should().Contain("$J=G91 Z10.000 F100",
            "the tool is lifted clear once the program is done");
    }

    /// <summary>
    /// The spindle gate: with the manual policy nothing turns the cutter on, so the console will not
    /// start the cut until the operator says they did.
    /// </summary>
    [Fact]
    public async Task WithoutTheSpindleConfirmed_TheCutIsRefused_InWords()
    {
        await RunToTheCutQuestionAsync();
        int sent = _stream.SentCommands.Count;

        await _console.AnswerAsync("cut:start");

        _console.Step.Should().Be(MillingConsoleStep.Cut);
        _console.Lines.Should().Contain(line => line.Text.Contains("스핀들"));
        _stream.SentCommands.Should().HaveCount(sent, "a refused start sends nothing");

        await _console.AnswerAsync("spindle:on");
        await _console.AnswerAsync("cut:start");
        await _console.ActiveRun!;

        _console.Step.Should().Be(MillingConsoleStep.Finish);
    }

    /// <summary>
    /// A setup that runs past the machine is refused before a program is loaded, with the check's own
    /// sentence — the operator is told which axis and by how much.
    /// </summary>
    [Fact]
    public async Task ASetupThatDoesNotFitTheMachine_IsRefused_AndNothingIsRun()
    {
        _machine.SetMaxTravel(new Point6D { X = 60, Y = 60, Z = -100 });

        await WalkToAirRunAsync();
        int sent = _stream.SentCommands.Count;

        await _console.AnswerAsync("air-run:start");

        _console.ActiveRun.Should().BeNull();
        _console.State.Should().Be(MillingConsoleState.Error);
        _console.Lines.Should().Contain(line => line.Text.Contains("행정"));
        _stream.SentCommands.Should().HaveCount(sent, "nothing is sent for a move the checks refused");
        _console.AirRunDone.Should().BeFalse();
    }

    // ── The run's controls ──────────────────────────────

    [Fact]
    public async Task PausingHoldsTheFeed_ResumingCarriesOn_AndStoppingEndsTheRun()
    {
        await RunToTheCutQuestionAsync();
        await _console.AnswerAsync("spindle:on");

        _stream.AutoRespond = false;
        await _console.AnswerAsync("cut:start");
        _console.State.Should().Be(MillingConsoleState.Cutting);
        _console.Question.Should().Contain("단계");

        await _console.AnswerAsync("cut:pause");
        _console.State.Should().Be(MillingConsoleState.Paused);
        _stream.SentCommands.Should().Contain("0x82", "a pause is a feed hold");

        // The line that was in flight when the feed was held still needs its acknowledgement, or the
        // controller would look silent rather than held.
        _stream.SimulateResponse("ok");

        await _console.AnswerAsync("cut:resume");
        _console.State.Should().Be(MillingConsoleState.Cutting);
        _stream.SentCommands.Should().Contain("0x81", "carrying on is a cycle start");

        await _console.AnswerAsync("cut:stop");
        await _console.ActiveRun!;

        _console.State.Should().Be(MillingConsoleState.Waiting);
        _stream.SentCommands.Should().Contain("0x18", "stopping is a soft reset");
        _console.Step.Should().Be(MillingConsoleStep.Cut, "the operator is back at the start question");
    }

    // ── ⑧ Finish, and stepping back ─────────────────────

    [Fact]
    public async Task RepeatingTheSameOperation_OffersToSkipTheAirRun()
    {
        await RunToFinishAsync();

        await _console.AnswerAsync("finish:again");

        _console.Step.Should().Be(MillingConsoleStep.AirRun);
        _console.AirRunDone.Should().BeTrue();
        _console.Choices.Select(choice => choice.Key).Should().Contain("air-run:skip");
        _console.Job.Operations.Should().HaveCount(2);

        await _console.AnswerAsync("air-run:skip");

        _console.Step.Should().Be(MillingConsoleStep.Cut);
    }

    /// <summary>
    /// Going back past the recommendation takes the operation out of the job and makes the air run be
    /// done again — the console says so, so nobody thinks the old trace still counts.
    /// </summary>
    [Fact]
    public async Task SteppingBackFromTheRecommendation_TakesTheOperationOut_AndTheAirRunWithIt()
    {
        await WalkToAirRunAsync();

        _console.Job.Operations.Should().HaveCount(1);

        _console.UndoCommand.Execute(null);

        _console.Prompt.Should().Be(MillingPrompt.Advice);
        _console.Job.Operations.Should().BeEmpty("the operation had not been cut yet");
        _console.AirRunDone.Should().BeFalse();
        _console.Lines.Should().Contain(line => line.Text.Contains("헛돌리기부터"));
        _console.Preview.IsValid.Should().BeFalse("there is nothing left to draw");
    }

    [Fact]
    public async Task Finishing_SaysWhatWasCut_AndWhereTheZeroIs()
    {
        await RunToFinishAsync();

        await _console.AnswerAsync("finish:done");

        _console.Prompt.Should().Be(MillingPrompt.Done);
        _console.Choices.Should().BeEmpty();
        _console.Lines.Should().Contain(line => line.Text.Contains("지금까지: 면 다듬기")
                                                && line.Text.Contains("원점은 그대로입니다"));
    }

    // ── Walking there ───────────────────────────────────

    private async Task WalkToOriginAsync()
    {
        await _console.AnswerAsync("stock:recommended");
        await _console.AnswerAsync("tool:EndMill:6");
    }

    /// <summary>
    /// The operator's answers up to ⑥, with the zero confirmed: after Z0 the controller reports the work
    /// position as zero, which is what the app's machine model follows.
    /// </summary>
    private async Task WalkToAirRunAsync()
    {
        await WalkToOriginAsync();
        await _console.AnswerAsync("origin:xy");
        await _console.AnswerAsync("origin:z");

        // What the controller reports once the zero is set: the same place reads as X0 Y0 Z0.
        _machine.SetG92Offset(new Point6D { X = 20, Y = 20, Z = -30 });

        await _console.AnswerAsync("shape:Face");
        await _console.AnswerAsync("shape:yes");
        await _console.AnswerAsync("material:Aluminium");

        _console.Prompt.Should().Be(MillingPrompt.Advice);
        _console.Question.Should().Contain("이대로 할까요");

        await _console.AnswerAsync("advice:apply");
    }

    private async Task RunToTheCutQuestionAsync()
    {
        await WalkToAirRunAsync();
        await _console.AnswerAsync("air-run:start");
        await _console.ActiveRun!;

        _console.Step.Should().Be(MillingConsoleStep.Cut);
    }

    private async Task RunToFinishAsync()
    {
        await RunToTheCutQuestionAsync();
        await _console.AnswerAsync("spindle:on");
        await _console.AnswerAsync("cut:start");
        await _console.ActiveRun!;

        _console.Prompt.Should().Be(MillingPrompt.Finish);
    }
}
