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
/// The console's hands over the real protocol and the real job runner: the answer keys, the number
/// keypad, the jog keys, the step band and the emergency stop.
/// </summary>
/// <remarks>
/// The keys are pressed the way the view presses them — through the pad's own commands — so what is
/// checked here is the same path a fingertip takes: a press, the console's answer, and the lines (if
/// any) the machine was sent. A keypad field that is offered at the wrong question, or a jog key that
/// moves something outside ③, would pass a console-only test and fail here.
/// </remarks>
public sealed class MillingConsolePadTests : IDisposable
{
    private readonly MockCommunicationStream _stream = new() { AutoRespond = true };
    private readonly IControllerProtocol _controller;
    private readonly MachineState _machine = new();
    private readonly JobRunner _runner;
    private readonly MillingConsoleViewModel _console;
    private readonly MillingConsolePadViewModel _pad;

    public MillingConsolePadTests()
    {
        _controller = new GrblProtocol(_stream);
        _runner = new JobRunner(_controller, new GCodeStreamer(_controller, TimeSpan.FromSeconds(5)));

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

        _pad = _console.Pad;
    }

    public void Dispose() => _stream.Dispose();

    // ── The answer board ────────────────────────────────

    [Fact]
    public async Task AnAnswerKey_PressesTheChoiceItNames()
    {
        await _pad.AnswerCommand.ExecuteAsync("stock:recommended");

        _console.Stock.Width.Should().Be(100);
        _console.Step.Should().Be(MillingConsoleStep.Tool, "the stock has been answered");
        _console.Lines.Should().Contain(line => line.IsOperator && line.Text.Contains("100"));
    }

    // ── The number keypad ───────────────────────────────

    [Fact]
    public void TheKeypad_OpensOnTheThreeStockSizes_StartingFromWhatTheJobHolds()
    {
        _pad.NumbersWanted.Should().BeTrue("① asks for numbers");
        _pad.Keypad.IsOpen.Should().BeTrue();
        _pad.Keypad.Fields.Select(field => field.Key).Should().Equal("width", "height", "thickness");
        _pad.Keypad.Fields.Select(field => field.Text).Should().Equal("100", "50", "20");
        _pad.Keypad.Field!.Key.Should().Be("width", "the first box is the one being typed into");
    }

    [Fact]
    public void PressingDigits_WritesThemIntoTheChosenBox_AndConfirmSendsTheThreeSizes()
    {
        _pad.Keypad.SelectCommand.Execute("width");
        _pad.Keypad.ClearCommand.Execute(null);
        _pad.Keypad.DigitCommand.Execute("1");
        _pad.Keypad.DigitCommand.Execute("2");
        _pad.Keypad.DigitCommand.Execute("0");

        _pad.Keypad.Field!.Text.Should().Be("120", "the box shows the digits as they are pressed");

        _pad.Keypad.ConfirmCommand.Execute(null);

        _console.Stock.Width.Should().Be(120);
        _console.Stock.Height.Should().Be(50, "the boxes that were not touched keep their numbers");
        _console.Step.Should().Be(MillingConsoleStep.Tool);
        _pad.Keypad.Fields.Select(field => field.Key).Should().ContainSingle("diameter",
            "② has one number, so the keypad now asks for one");
    }

    [Fact]
    public void ABoxThatIsNotANumber_StopsTheConfirmAndSaysSo()
    {
        _pad.Keypad.SelectCommand.Execute("thickness");
        _pad.Keypad.ClearCommand.Execute(null);
        _pad.Keypad.ConfirmCommand.Execute(null);   // "0" is not a thickness

        _pad.Keypad.Invalid.Should().BeTrue();
        _pad.Keypad.Fields.Last().IsSelected.Should().BeTrue("the box to look at stays selected");
        _console.Step.Should().Be(MillingConsoleStep.Stock, "nothing was sent");
    }

    [Fact]
    public void ADecimalPoint_GoesInOnce()
    {
        _pad.Keypad.SelectCommand.Execute("height");
        _pad.Keypad.ClearCommand.Execute(null);
        _pad.Keypad.DigitCommand.Execute("2");
        _pad.Keypad.DotCommand.Execute(null);
        _pad.Keypad.DotCommand.Execute(null);
        _pad.Keypad.DigitCommand.Execute("5");

        _pad.Keypad.Field!.Text.Should().Be("2.5");
    }

    // ── The band ────────────────────────────────────────

    [Fact]
    public async Task TheBand_CountsTheEightSteps_AndMovesWithTheQuestion()
    {
        _pad.Band.Should().HaveCount(8);
        _pad.Band[0].Number.Should().Be("①");
        _pad.Band[0].IsNow.Should().BeTrue();
        _pad.Band[0].AutomationId.Should().Be("milling.band.1");
        _pad.Band[^1].IsNow.Should().BeFalse();

        await _pad.AnswerCommand.ExecuteAsync("stock:recommended");

        _pad.Band[0].IsDone.Should().BeTrue("① has been answered");
        _pad.Band[1].IsNow.Should().BeTrue("② is the question on screen");
    }

    // ── The jog keys ────────────────────────────────────

    [Fact]
    public async Task TheJogKeys_ComeOutOnlyWhereMovingIsAllowed()
    {
        _pad.JogWanted.Should().BeFalse("nothing moves while the stock is being answered");

        await WalkToOriginAsync();

        _pad.JogWanted.Should().BeTrue("③ is where the machine is moved");
        _pad.NumbersWanted.Should().BeFalse();
        _pad.Keypad.IsOpen.Should().BeFalse("the keypad has no question to answer here");

        _pad.SetJogStepCommand.Execute(0.5);
        _console.JogStep.Should().Be(0.5);
        _pad.JogStepText.Should().Contain("0.5");

        await _pad.JogCommand.ExecuteAsync("X+");

        _stream.SentCommands.Should().Contain(command => command.Contains("X0.5"),
            "a jog key moves by the step the operator chose, at the feed the console sets");
    }

    // ── The emergency stop ──────────────────────────────

    [Fact]
    public async Task TheEmergencyKey_SaysNothingWasRunning_WhenTheMachineIsStill()
    {
        await _pad.EmergencyCommand.ExecuteAsync(null);

        _console.Lines[^1].Text.Should().Be(MillingConsoleSpeech.NotRunning);
        _stream.SentCommands.Should().BeEmpty("there was nothing to stop");
    }

    // ── Walking to ③ ────────────────────────────────────

    /// <summary>Answers ① and ② so the conversation stands at ③ with the recommended answers.</summary>
    private async Task WalkToOriginAsync()
    {
        await _pad.AnswerCommand.ExecuteAsync("stock:recommended");

        string tool = _console.Choices[0].Key;
        await _pad.AnswerCommand.ExecuteAsync(tool);
    }
}
