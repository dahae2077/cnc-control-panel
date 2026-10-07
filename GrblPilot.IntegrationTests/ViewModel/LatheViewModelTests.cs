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

        console.SelectActionCommand.Execute("Facing");
        console.Depth = 2;
        console.AddStepCommand.Execute(null);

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

        console.SelectActionCommand.Execute("Rapid");
        console.MoveX = "44";
        console.MoveZ = "2";
        console.AddStepCommand.Execute(null);

        console.SelectActionCommand.Execute("Turning");
        console.StartDiameter = 20;
        console.EndDiameter = 16;
        console.Length = 30;
        console.AddStepCommand.Execute(null);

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

        console.SelectActionCommand.Execute("Turning");
        console.StartDiameter = 20;
        console.EndDiameter = 16;
        console.AddStepCommand.Execute(null);

        console.StartDiameter = 16;
        console.EndDiameter = 12;
        console.AddStepCommand.Execute(null);

        console.Feed = 333;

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

        console.SelectActionCommand.Execute("Grooving");
        console.ToolWidth = 3;
        console.GrooveWidth = 2;
        console.AddStepCommand.Execute(null);

        console.CanRun.Should().BeFalse();
        console.Error.Should().NotBeEmpty("the console says why, in the operator's own language");
        console.LoadIntoJobCommand.CanExecute(null).Should().BeFalse();

        // A step carries the sizes it was added with, so fixing the width and adding it again is what
        // makes the sequence runnable — not editing the number after the fact.
        console.GrooveWidth = 6;
        console.Sequence.Clear();
        console.AddStepCommand.Execute(null);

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

        console.SelectActionCommand.Execute("Rapid");
        console.MoveX = string.Empty;
        console.MoveZ = string.Empty;

        console.AddStepCommand.Execute(null);

        console.Sequence.Count.Should().Be(0);
        console.Status.Should().NotBeEmpty();
    }

    /// <summary>A step can be taken back out, moved, or the whole list cleared.</summary>
    [Fact]
    public void TheSequence_CanBeReorderedAndCleared()
    {
        LatheViewModel console = Console;

        console.AddStepCommand.Execute(null);
        console.SelectActionCommand.Execute("Dwell");
        console.DwellSeconds = 2;
        console.AddStepCommand.Execute(null);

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

        console.SelectActionCommand.Execute("Turning");
        console.AddStepCommand.Execute(null);
        string shown = console.Program;

        console.LoadIntoJobCommand.Execute(null);

        runner.Lines.Should().Equal(shown.Split(Environment.NewLine),
            "the job holds exactly the program the console showed");
        runner.State.Should().Be(JobState.Idle, "loading is not starting");
        job.CanStart.Should().BeTrue("a generated program is started like a file");
        asked.Should().BeTrue("the console hands the operator to the screen the program runs from");
    }

    /// <summary>
    /// The script mirrors the sequence as the operator builds it, and reading it back replaces the
    /// sequence and takes its settings: the console's "저장했다가 손으로 고쳐 다시 열기" in one object.
    /// </summary>
    [Fact]
    public void TheScript_MirrorsTheSequence_AndReadsBack()
    {
        LatheViewModel console = Console;

        console.SelectActionCommand.Execute("Facing");
        console.Depth = 1;
        console.AddStepCommand.Execute(null);

        console.ScriptText.Should().Contain("단면 깊이").And.Contain("[단계]",
            "the editor is the operator's own language");

        console.ScriptText = "소재 = 30\n\n[단계]\n단면 깊이 = 3\n주축정지";
        console.ApplyScriptCommand.Execute(null);

        console.Sequence.Count.Should().Be(2);
        console.Sequence.Steps[0].Step.Should().Be(LatheStep.Facing(3));
        console.Sequence.Steps[1].Step.Should().Be(LatheStep.SpindleOff());
        console.StockDiameter.Should().Be(30, "the script's settings become the console's");
        console.Program.Should().Contain("G0 X34 Z2",
            "the settings the script brought reach the program: a Ø30 stock clears at Ø34");
    }

    /// <summary>A script line that cannot be read is reported by number, and the sequence is left alone.</summary>
    [Fact]
    public void AScriptThatCannotBeRead_IsReportedAndChangesNothing()
    {
        LatheViewModel console = Console;

        console.AddStepCommand.Execute(null);
        int before = console.Sequence.Count;

        console.ScriptText = "단면 깊이 = 깊게";
        console.ApplyScriptCommand.Execute(null);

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

        console.SelectActionCommand.Execute("Threading");
        console.Action.Should().Be(LatheStepType.Threading);
        console.IsThreading.Should().BeTrue();
        console.NeedsThread.Should().BeTrue();
        console.NeedsMove.Should().BeFalse();
        console.IsCut.Should().BeTrue();

        console.SelectActionCommand.Execute("SpindleOff");
        console.IsSpindleOff.Should().BeTrue();
        console.IsCut.Should().BeFalse("a spindle stop cuts nothing, so there is no drawing");
        console.NeedsMove.Should().BeFalse();

        // An action that is not one leaves the console where it was.
        console.SelectActionCommand.Execute("Nonsense");
        console.Action.Should().Be(LatheStepType.SpindleOff);
    }

    /// <summary>
    /// The preview is the promise, exactly as in the wizard: changing a number redraws the cut the
    /// action would make.
    /// </summary>
    [Fact]
    public void ChangingANumber_RedrawsTheCut()
    {
        LatheViewModel console = Console;

        console.SelectActionCommand.Execute("Turning");
        console.StockDiameter = 30;

        console.Preview.IsValid.Should().BeTrue();
        console.Preview.StockDiameter.Should().Be(30);
        console.DimensionFields.Single(f => f.Field == LatheField.Length).IsPlaced.Should().BeTrue();
        console.DimensionFields.Single(f => f.Field == LatheField.Depth).IsPlaced.Should().BeFalse(
            "a turn has no face depth to measure");
    }
}
