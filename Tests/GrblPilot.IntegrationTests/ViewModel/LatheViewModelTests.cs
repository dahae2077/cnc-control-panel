using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Lathe;
using GrblPilot.UI.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The lathe console against the real composition: the steps the buttons build, the program they
/// transpile to, the Korean script that mirrors them, and what becomes of the job when a program is
/// loaded or run.
/// </summary>
/// <remarks>
/// The runner is the real one (<c>JobRunner</c>), so "loaded into the job" is checked where it matters.
/// Starting a program needs a controller, so the run paths are covered in the UI scenarios; what is
/// checked here is the shape a button press leaves behind, and the refusals that happen before a
/// program is ever sent.
/// </remarks>
public sealed class LatheViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LatheViewModel Console => _services.GetRequiredService<LatheViewModel>();

    /// <summary>The console opens with nothing to run, and says where the operator starts.</summary>
    [Fact]
    public void TheConsole_StartsWithAnEmptySequence()
    {
        LatheViewModel console = Console;

        console.Sequence.IsEmpty.Should().BeTrue("nothing has been pressed yet");
        console.CanRun.Should().BeFalse("an empty sequence has nothing to send");
        console.Program.Should().NotBeNullOrWhiteSpace("the box says what to do rather than going blank");
        console.Sequence.Program.Should().Contain("Nothing to run",
            "the promise is the operator's own language, and English is the fallback");
        console.Summary.Should().BeEmpty();
    }

    /// <summary>
    /// Pressing a cut button stacks a step, and the program is the transpiled answer to it: the
    /// operator sees the GCode the press added without typing a G-word.
    /// </summary>
    [Fact]
    public void APress_BuildsAStepAndTheProgramItMeans()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Facing");
        console.Numbers.Depth = 2;
        console.Palette.AddStepCommand.Execute(null);

        console.Sequence.Count.Should().Be(1);
        console.CanRun.Should().BeTrue();
        console.Program.Should().Contain("G21").And.Contain("G7").And.Contain("M30");
        console.Program.Should().Contain("G0 Z-1").And.Contain("G0 Z-2", "a 2mm face is two passes");
        console.Program.Should().Contain("G1 X0 F200", "the face is taken to the centre");
        console.Status.Should().NotBeEmpty("the console says the step was added");
    }

    /// <summary>
    /// The steps stack in the order they were pressed, and the GCode follows that order — a sequence
    /// is a program, not a set of cuts.
    /// </summary>
    [Fact]
    public void TheSteps_StackInTheOrderTheyWerePressed()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Rapid");
        console.Numbers.MoveX = "44";
        console.Numbers.MoveZ = "2";
        console.Palette.AddStepCommand.Execute(null);

        console.Palette.SelectActionCommand.Execute("Turning");
        console.Numbers.StartDiameter = 20;
        console.Numbers.EndDiameter = 16;
        console.Numbers.Length = 30;
        console.Palette.AddStepCommand.Execute(null);

        console.Sequence.Count.Should().Be(2);
        console.Sequence.Steps[0].Number.Should().Be(1);
        console.Sequence.Steps[0].Step.Should().Be(LatheStep.Rapid(44, 2));
        console.Sequence.Steps[1].Step.Should().Be(LatheStep.Turning(20, 16, 30));
        console.Program.Should().Contain("G0 X44 Z2", "the move comes first");
        console.Program.Should().Contain("G1 X16 Z-30 F200", "the turn comes after it");
    }

    /// <summary>
    /// One feed setting reaches every cut in the sequence: the operator sets it once and the whole
    /// program takes it.
    /// </summary>
    [Fact]
    public void ASetting_ReachesEveryCutInTheSequence()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Turning");
        console.Numbers.StartDiameter = 20;
        console.Numbers.EndDiameter = 16;
        console.Palette.AddStepCommand.Execute(null);

        console.Numbers.StartDiameter = 16;
        console.Numbers.EndDiameter = 12;
        console.Palette.AddStepCommand.Execute(null);

        console.Numbers.Feed = 333;

        console.Program.Should().NotContain("F200", "the new feed replaces the setting every cut shares");
        console.Program.Should().Contain("F333");
    }

    /// <summary>
    /// A cut that cannot be made is refused with a reason, and there is nothing to run: a program that
    /// would take the walls of a groove with it must not sit in the sequence looking runnable.
    /// </summary>
    [Fact]
    public void ACutThatCannotBeMade_IsRefusedWithAReason()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Grooving");
        console.Numbers.ToolWidth = 3;
        console.Numbers.GrooveWidth = 2;
        console.Palette.AddStepCommand.Execute(null);

        console.CanRun.Should().BeFalse();
        console.Error.Should().NotBeEmpty("the console says why, in the operator's own language");
        console.Run.LoadIntoJobCommand.CanExecute(null).Should().BeFalse();

        // A step carries the sizes it was added with, so fixing the width and adding it again is what
        // makes the sequence runnable — not editing the number after the fact.
        console.Numbers.GrooveWidth = 6;
        console.Sequence.Clear();
        console.Palette.AddStepCommand.Execute(null);

        console.CanRun.Should().BeTrue();
        console.Error.Should().BeEmpty();
    }

    /// <summary>
    /// A move with no axis named would do nothing, so the press is refused with a word instead of
    /// stacking an empty rapid.
    /// </summary>
    [Fact]
    public void AMoveWithNoAxis_IsRefused()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Rapid");
        console.Numbers.MoveX = string.Empty;
        console.Numbers.MoveZ = string.Empty;

        console.Palette.AddStepCommand.Execute(null);

        console.Sequence.Count.Should().Be(0);
        console.Status.Should().NotBeEmpty();
    }

    /// <summary>A step can be taken back out, moved, or the whole list cleared.</summary>
    [Fact]
    public void TheSequence_CanBeReorderedAndCleared()
    {
        LatheViewModel console = Console;

        console.Palette.AddStepCommand.Execute(null);
        console.Palette.SelectActionCommand.Execute("Dwell");
        console.Numbers.DwellSeconds = 2;
        console.Palette.AddStepCommand.Execute(null);

        console.Sequence.Steps[0].Step.Type.Should().Be(LatheStepType.Facing);
        console.Sequence.Steps[1].Step.Type.Should().Be(LatheStepType.Dwell);

        console.Sequence.MoveStepUpCommand.Execute(console.Sequence.Steps[1]);
        console.Sequence.Steps[0].Step.Type.Should().Be(LatheStepType.Dwell);
        console.Sequence.Steps[0].Number.Should().Be(1, "the numbers follow the new order");

        console.Sequence.RemoveStepCommand.Execute(console.Sequence.Steps[0]);
        console.Sequence.Count.Should().Be(1);

        console.Sequence.ClearStepsCommand.Execute(null);
        console.Sequence.IsEmpty.Should().BeTrue();
        console.CanRun.Should().BeFalse();
    }

    /// <summary>
    /// Loading hands the program the buttons built to the job, and that is all it does to the machine:
    /// it becomes the loaded program — named and ready to start — and the shell is asked for the
    /// screen that runs it.
    /// </summary>
    [Fact]
    public void LoadIntoJob_PutsTheProgramInTheRunner_AndAsksForTheMainScreen()
    {
        LatheViewModel console = Console;
        IJobRunner runner = _services.GetRequiredService<IJobRunner>();
        JobViewModel job = _services.GetRequiredService<JobViewModel>();
        IShellNavigation navigation = _services.GetRequiredService<IShellNavigation>();
        bool asked = false;

        navigation.MainScreenRequested += (_, _) => asked = true;

        console.Palette.SelectActionCommand.Execute("Turning");
        console.Palette.AddStepCommand.Execute(null);
        string shown = console.Program;

        console.Run.LoadIntoJobCommand.Execute(null);

        runner.Lines.Should().Equal(shown.Split(Environment.NewLine),
            "the job holds exactly the program the console showed");
        runner.State.Should().Be(JobState.Idle, "loading is not starting");
        job.CanStart.Should().BeTrue("a generated program is started like a file");
        asked.Should().BeTrue("the console hands the operator to the screen the program runs from");
    }

    /// <summary>
    /// The export press loads the action's own program into the job and asks for the main screen, and
    /// that is all it does to the machine: the console makes a program, the main screen runs it, and a
    /// press next to a number never starts the spindle.
    /// </summary>
    [Fact]
    public void ExportToMain_LoadsTheProgramAndAsksForTheMainScreen()
    {
        LatheViewModel console = Console;
        IJobRunner runner = _services.GetRequiredService<IJobRunner>();
        IShellNavigation navigation = _services.GetRequiredService<IShellNavigation>();
        bool asked = false;

        navigation.MainScreenRequested += (_, _) => asked = true;

        console.Palette.SelectActionCommand.Execute("Facing");
        console.Numbers.Depth = 2;
        console.Run.ExportToMainCommand.Execute(null);

        runner.Lines.Should().Contain("G1 X0 F200", "the face is taken to the centre");
        runner.Lines.Should().Contain("G0 Z-2", "and the depth on screen reaches the program");
        runner.State.Should().Be(JobState.Idle,
            "exporting loads a program; it does not start the machine");
        asked.Should().BeTrue("the operator is shown the screen the program is run from");
        console.Sequence.IsEmpty.Should().BeTrue("exporting the action does not touch the sequence");
        console.Status.Should().NotBeEmpty();
    }

    /// <summary>
    /// A step is edited where it stands: the palette takes the step's own action and numbers, the add
    /// press becomes an apply press, and applying changes that row without moving it.
    /// </summary>
    [Fact]
    public void EditingAStep_LoadsItIntoThePaletteAndChangesItInPlace()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Dwell");
        console.Numbers.DwellSeconds = 1;
        console.Palette.AddStepCommand.Execute(null);

        console.Palette.SelectActionCommand.Execute("Turning");
        console.Palette.AddStepCommand.Execute(null);

        console.Sequence.Count.Should().Be(2);

        console.Palette.EditStepCommand.Execute(console.Sequence.Steps[0]);

        console.Palette.IsEditing.Should().BeTrue("the palette is changing a step, not adding one");
        console.Palette.Action.Should().Be(LatheStepType.Dwell, "the step's own action is loaded");
        console.Numbers.DwellSeconds.Should().Be(1);

        // Only a step's own numbers are loaded: editing the pause must not blank the turn's diameters.
        console.Numbers.StartDiameter.Should().Be(20, "a pause does not name a diameter, so the turn's is kept");

        console.Numbers.DwellSeconds = 4;
        console.Palette.ApplyEditCommand.Execute(null);

        console.Palette.IsEditing.Should().BeFalse();
        console.Sequence.Count.Should().Be(2, "an edit changes a step, it does not add one");
        console.Sequence.Steps[0].Step.Should().Be(LatheStep.Dwell(4));
        console.Sequence.Steps[0].Number.Should().Be(1, "the step keeps its place in the order");
        console.Sequence.Steps[1].Step.Type.Should().Be(LatheStepType.Turning);
    }

    /// <summary>Leaving an edit alone changes nothing: the step is as it was.</summary>
    [Fact]
    public void CancellingAnEdit_LeavesTheStepAsItWas()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Dwell");
        console.Numbers.DwellSeconds = 2;
        console.Palette.AddStepCommand.Execute(null);

        console.Palette.EditStepCommand.Execute(console.Sequence.Steps[0]);
        console.Numbers.DwellSeconds = 9;
        console.Palette.CancelEditCommand.Execute(null);

        console.Palette.IsEditing.Should().BeFalse();
        console.Sequence.Steps[0].Step.Should().Be(LatheStep.Dwell(2), "the step was left alone");
    }

    /// <summary>
    /// The script mirrors the sequence as the operator builds it, and reading it back replaces the
    /// sequence and takes its settings: the console's "저장했다가 손으로 고쳐 다시 열기" in one object.
    /// </summary>
    [Fact]
    public void TheScript_MirrorsTheSequence_AndReadsBack()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Facing");
        console.Numbers.Depth = 1;
        console.Palette.AddStepCommand.Execute(null);

        console.Script.Text.Should().Contain("단면 깊이").And.Contain("[단계]",
            "the editor is the operator's own language");

        console.Script.Text = "소재 = 30\n\n[단계]\n단면 깊이 = 3\n주축정지";
        console.Script.ApplyCommand.Execute(null);

        console.Sequence.Count.Should().Be(2);
        console.Sequence.Steps[0].Step.Should().Be(LatheStep.Facing(3));
        console.Sequence.Steps[1].Step.Should().Be(LatheStep.SpindleOff());
        console.Numbers.StockDiameter.Should().Be(30, "the script's settings become the console's");
        console.Program.Should().Contain("G0 X34 Z2",
            "the settings the script brought reach the program: a Ø30 stock clears at Ø34");
    }

    /// <summary>A script line that cannot be read is reported by number, and the sequence is left alone.</summary>
    [Fact]
    public void AScriptThatCannotBeRead_IsReportedAndChangesNothing()
    {
        LatheViewModel console = Console;

        console.Palette.AddStepCommand.Execute(null);
        int before = console.Sequence.Count;

        console.Script.Text = "단면 깊이 = 깊게";
        console.Script.ApplyCommand.Execute(null);

        console.Sequence.Count.Should().Be(before, "a refused script does not touch the sequence");
        console.Status.Should().Contain("Line 1", "the operator is told which line to look at");
    }

    /// <summary>
    /// Only the numbers the chosen action reads are on the page, so it says what it is about to do
    /// instead of offering settings that would do nothing.
    /// </summary>
    [Fact]
    public void ChoosingAnAction_ShowsTheNumbersItReads()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Threading");
        console.Palette.Action.Should().Be(LatheStepType.Threading);
        console.Palette.IsThreading.Should().BeTrue();
        console.Palette.NeedsThread.Should().BeTrue();
        console.Palette.NeedsMove.Should().BeFalse();
        console.Palette.IsCut.Should().BeTrue();

        console.Palette.SelectActionCommand.Execute("SpindleOff");
        console.Palette.IsSpindleOff.Should().BeTrue();
        console.Palette.IsCut.Should().BeFalse("a spindle stop cuts nothing, so there is no drawing");
        console.Palette.NeedsMove.Should().BeFalse();

        // An action that is not one leaves the console where it was.
        console.Palette.SelectActionCommand.Execute("Nonsense");
        console.Palette.Action.Should().Be(LatheStepType.SpindleOff);
    }

    /// <summary>
    /// The script and the program are two views of one thing, and picking a line in one moves the other:
    /// a step is one line of the script and a block of program lines — a chamfer's several passes are
    /// still one line of the script — so the pick lands on the block, not on a single line.
    /// </summary>
    [Fact]
    public void PickingAScriptLine_SelectsTheProgramLinesItStandsFor()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Turning");
        console.Palette.AddStepCommand.Execute(null);

        string[] script = console.Script.Text.Split(Environment.NewLine);
        int stepLine = Array.FindIndex(script, line => line.StartsWith("외경")) + 1;

        stepLine.Should().BeGreaterThan(0, "the turn is a line of the script");

        console.Script.Line = stepLine;

        console.Script.ProgramLine.Should().BeGreaterThan(0, "the step's block in the program");
        console.Script.ProgramSpan.Should().BeGreaterThan(1, "a turn is several passes, so several lines");

        string[] program = console.Program.Split(Environment.NewLine);
        program[console.Script.ProgramLine - 1].Should().Be("M3 S800",
            "the step's own lines start at the spindle it needed");

        // And back: the machine reaching a line inside that block lights up the step that asked for it.
        console.Script.ProgramLine += console.Script.ProgramSpan - 1;

        console.Script.Line.Should().Be(stepLine, "any line of the block belongs to the step");
    }

    /// <summary>
    /// The preview is the promise, exactly as in the wizard: changing a number redraws the cut the
    /// action would make.
    /// </summary>
    [Fact]
    public void ChangingANumber_RedrawsTheCut()
    {
        LatheViewModel console = Console;

        console.Palette.SelectActionCommand.Execute("Turning");
        console.Numbers.StockDiameter = 30;

        console.Palette.Preview.IsValid.Should().BeTrue();
        console.Palette.Preview.StockDiameter.Should().Be(30);
        console.Palette.DimensionFields.Single(f => f.Field == LatheField.Length).IsPlaced.Should().BeTrue();
        console.Palette.DimensionFields.Single(f => f.Field == LatheField.Depth).IsPlaced.Should().BeFalse(
            "a turn has no face depth to measure");
    }

    /// <summary>
    /// The line the machine reports marks the cuts up to the step under the tool — and a step is not a
    /// line of the script: the settings stand above the steps, so a step index taken from a line number
    /// would mark the whole sequence cut the moment the run reached its first step.
    /// </summary>
    [Fact]
    public void TheMachinesLine_TakesOnlyTheCutsUpToTheStepUnderTheTool()
    {
        LatheViewModel console = Console;

        console.Numbers.StockDiameter = 30;
        console.Numbers.StockLength = 50;
        console.Machine.AddStockCommand.Execute(null);

        console.Palette.SelectActionCommand.Execute("Facing");
        console.Numbers.Depth = 1;
        console.Palette.AddStepCommand.Execute(null);

        console.Numbers.Depth = 2;
        console.Palette.AddStepCommand.Execute(null);

        string[] script = console.Script.Text.Split(Environment.NewLine);
        int first = Array.FindIndex(script, line => line.StartsWith("단면")) + 1;

        first.Should().BeGreaterThan(1, "the script's settings stand above its steps");

        console.Script.Line = first;
        int programLine = console.Script.ProgramLine;
        int redraws = 0;

        console.Machine.Changed += (_, _) => redraws++;

        console.ShowMachineLine(programLine);

        redraws.Should().Be(1, "only the first face is under the tool; the second has not been cut yet");
    }

    /// <summary>
    /// Talking is the console's front door: the step a line names goes into the same list the buttons
    /// fill, and the answer names the step it became — a console that only reads back what it
    /// understood leaves the operator guessing whether the line went in.
    /// </summary>
    [Fact]
    public void Talking_AddsTheStep_AndNamesItsNumber()
    {
        LatheViewModel console = Console;

        Say(console, "외경 16 30");

        console.Sequence.Count.Should().Be(1);
        console.Conversation.Lines[^2].Text.Should().Contain("Ø16", "the console reads the step back");
        console.Conversation.Lines[^1].Text.Should().Contain("번째 단계로 넣었습니다");
        console.Program.Should().Contain("G1 X16 Z-30");
        console.Status.Should().NotBeEmpty();
    }

    /// <summary>
    /// A misread line is undone in the words it was said in: "지워" takes the last step back out, the
    /// program and the picture follow, and the answer says what went.
    /// </summary>
    [Fact]
    public void SayingRemove_TakesTheLastStepBackOut()
    {
        LatheViewModel console = Console;

        Say(console, "단면 1");
        Say(console, "외경 16 30");
        console.Sequence.Count.Should().Be(2);

        string program = console.Program;

        Say(console, "지워");

        console.Sequence.Count.Should().Be(1);
        console.Conversation.Lines[^1].Text.Should().Contain("마지막 단계를 지웠습니다").And.Contain("1단계 남았습니다");
        console.Program.Should().NotBe(program).And.NotContain("G1 X16 Z-30");
        console.Status.Should().NotBeEmpty();
    }

    /// <summary>
    /// The same correction without the keyboard: the undo key takes the last step back out and answers
    /// where the spoken "지워" would — the operator's other hand is on the handwheel, so a correction
    /// that needs typing is one they skip.
    /// </summary>
    [Fact]
    public void PressingUndo_TakesTheLastStepBackOut()
    {
        LatheViewModel console = Console;

        Say(console, "단면 1");
        Say(console, "외경 16 30");

        console.CanUndo.Should().BeTrue();
        console.UndoCommand.CanExecute(null).Should().BeTrue();

        string program = console.Program;

        console.UndoCommand.Execute(null);

        console.Sequence.Count.Should().Be(1);
        console.CanUndo.Should().BeTrue();
        console.Conversation.Lines[^1].Text.Should().Contain("마지막 단계를 지웠습니다").And.Contain("1단계 남았습니다");
        console.Program.Should().NotBe(program).And.NotContain("G1 X16 Z-30");
        console.Status.Should().NotBeEmpty();

        console.UndoCommand.Execute(null);

        console.Sequence.IsEmpty.Should().BeTrue();
        console.CanUndo.Should().BeFalse("the key goes dark when there is nothing left to take back");
        console.UndoCommand.CanExecute(null).Should().BeFalse();
        console.ShowGuide.Should().BeTrue("an empty console shows the guide again");
        console.Conversation.Lines[^1].Text.Should().Contain("모두 지웠습니다");
    }

    /// <summary>"2번 지워" names one step, and the list renumbers what is left.</summary>
    [Fact]
    public void SayingANumber_TakesThatStepOut()
    {
        LatheViewModel console = Console;

        Say(console, "단면 1");
        Say(console, "단면 2");
        Say(console, "단면 3");

        Say(console, "2번 지워");

        console.Sequence.Count.Should().Be(2);
        console.Sequence.Steps.Select(step => step.Step.Depth).Should().Equal(1, 3);
        console.Conversation.Lines[^1].Text.Should().Contain("번째 단계를 지웠습니다");
        console.Program.Should().Contain("G0 Z-3", "the third face is still there");
    }

    /// <summary>"전부 지워" empties the list, and saying it again says there is nothing left.</summary>
    [Fact]
    public void SayingClear_TakesEveryStepOut()
    {
        LatheViewModel console = Console;

        Say(console, "단면 1");
        Say(console, "단면 2");

        Say(console, "전부 지워");

        console.Sequence.IsEmpty.Should().BeTrue();
        console.CanRun.Should().BeFalse();
        console.Conversation.Lines[^1].Text.Should().Contain("모두 지웠습니다");

        Say(console, "지워");

        console.Conversation.Lines[^1].Text.Should().Contain("지울 단계가 없습니다");
    }

    /// <summary>Says a line the way the operator does — through the command the press runs.</summary>
    private static void Say(LatheViewModel console, string line)
    {
        console.Conversation.Command = line;
        console.SayCommand.Execute(null);
    }
}
