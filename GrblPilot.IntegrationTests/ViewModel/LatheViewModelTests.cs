using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Lathe;
using GrblPilot.UI.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The lathe wizard against the real composition: the parameters it is handed, the picture and the
/// program they show, and what becomes of the job when that program is loaded into it.
/// </summary>
/// <remarks>
/// The runner is the real one (<c>JobRunner</c>), so "loaded into the job" is checked where it matters —
/// the lines the sender would stream, and the job bar that has to name them.
/// </remarks>
public sealed class LatheViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LatheViewModel Wizard => _services.GetRequiredService<LatheViewModel>();

    [Fact]
    public void TheWizard_StartsWithAProgramItCanLoad()
    {
        LatheViewModel wizard = Wizard;

        wizard.Operation.Should().Be(LatheOperation.Facing, "facing is what a bar starts with");
        wizard.IsFacing.Should().BeTrue();
        wizard.NeedsStockDiameter.Should().BeTrue();
        wizard.NeedsDepth.Should().BeTrue();
        wizard.NeedsLength.Should().BeFalse("a facing pass is measured along Z, not to a length");
        wizard.Error.Should().BeEmpty();
        wizard.CanLoad.Should().BeTrue();
        wizard.Summary.Should().NotBeNullOrWhiteSpace("the operator sees what the program will do");
        wizard.Program.Should().Contain("G21").And.Contain("G18").And.Contain("G7").And.Contain("M30");
    }

    /// <summary>
    /// The preview is the promise: what is on screen is what will run. Changing a number has to rebuild
    /// it — the picture and the program both — or the operator approves one cut and makes another.
    /// </summary>
    [Fact]
    public void ChangingANumber_RebuildsThePreviewAndTheProgram()
    {
        LatheViewModel wizard = Wizard;
        string before = wizard.Program;

        wizard.StockDiameter = 30;

        wizard.Program.Should().NotBe(before);
        wizard.Program.Should().Contain("face Ø30", "the stock is in the program's own description");
        wizard.Preview.StockDiameter.Should().Be(30, "the picture follows the same number");
    }

    /// <summary>
    /// The picture is a series of steps: one per pass plus the stock it starts from, named for the
    /// operator and carrying their own place in the sequence.
    /// </summary>
    [Fact]
    public void ThePreview_IsASeriesOfStepsTheOperatorCanRead()
    {
        LatheViewModel wizard = Wizard;

        wizard.SelectOperationCommand.Execute("Turning");
        wizard.Length = 30;

        wizard.Preview.IsValid.Should().BeTrue();
        wizard.Preview.Finished.Should().NotBeEmpty("the finished size is what the cut aims at");
        wizard.Steps.Should().HaveCount(wizard.Preview.Stages.Count);
        wizard.Steps[0].Number.Should().Be(1, "the steps are counted from one");
        wizard.Steps[^1].Index.Should().Be(wizard.LastStepIndex, "the last step is the finished part");
        wizard.Steps.Should().OnlyContain(step => !string.IsNullOrWhiteSpace(step.Caption));
    }

    /// <summary>
    /// The operation decides which numbers the page asks for — a thread has a pitch and passes and no
    /// stock diameter, a turned outside diameter has the sizes at both ends.
    /// </summary>
    [Fact]
    public void ChoosingAnOperation_ShowsTheNumbersItReads()
    {
        LatheViewModel wizard = Wizard;

        wizard.SelectOperationCommand.Execute("Threading");

        wizard.Operation.Should().Be(LatheOperation.Threading);
        wizard.IsThreading.Should().BeTrue();
        wizard.NeedsThread.Should().BeTrue();
        wizard.NeedsStockDiameter.Should().BeFalse("a thread is measured by its nominal diameter");
        wizard.NeedsStartDiameter.Should().BeFalse();
        wizard.Program.Should().Contain("thread M30x1.5", "the nominal size and the pitch");

        wizard.SelectOperationCommand.Execute("Turning");

        wizard.Operation.Should().Be(LatheOperation.Turning);
        wizard.NeedsStartDiameter.Should().BeTrue();
        wizard.NeedsEndDiameter.Should().BeTrue();
        wizard.NeedsThread.Should().BeFalse();
        wizard.Program.Should().Contain("turn Ø20-Ø20 over 20");
    }

    /// <summary>
    /// The thread's own way of being written and the spindle's speed mode are chosen by their own
    /// commands, and the program follows the choice.
    /// </summary>
    [Fact]
    public void TheThreadMethodAndTheSpindleMode_AreChosenByTheirCommands()
    {
        LatheViewModel wizard = Wizard;

        wizard.SelectOperationCommand.Execute("Threading");

        wizard.IsCannedThread.Should().BeTrue("the canned cycle is the fewest blocks");
        wizard.Program.Should().Contain("G76 ");

        wizard.SelectThreadMethodCommand.Execute("RepeatedPasses");

        wizard.IsRepeatedThread.Should().BeTrue();
        wizard.IsCannedThread.Should().BeFalse();
        wizard.Program.Should().Contain("G33 Z-20 K1.5");

        wizard.SelectSpindleModeCommand.Execute("ConstantSurface");

        wizard.IsConstantSurface.Should().BeTrue();
        wizard.Program.Should().Contain("G33 Z-20 K1.5",
            "a thread holds one speed whatever the spindle mode says");

        wizard.SelectOperationCommand.Execute("Turning");

        wizard.Program.Should().Contain("G96 M3 S120 D2000",
            "a turned diameter follows the surface speed instead");

        // A parameter that is not one of the modes leaves the wizard where it was.
        wizard.SelectSpindleModeCommand.Execute("Nonsense");
        wizard.IsConstantSurface.Should().BeTrue();
    }

    [Fact]
    public void SelectingSomethingThatIsNotAnOperation_LeavesTheWizardAlone()
    {
        LatheViewModel wizard = Wizard;
        string before = wizard.Program;

        wizard.SelectOperationCommand.Execute("Nonsense");
        wizard.SelectOperationCommand.Execute("-1");
        wizard.SelectOperationCommand.Execute(null);

        wizard.Operation.Should().Be(LatheOperation.Facing);
        wizard.Program.Should().Be(before);
    }

    /// <summary>
    /// Parameters that cannot be cut are refused with a reason instead of being loaded: a program that
    /// would take the walls of a groove with it must not sit in the job looking runnable. The picture is
    /// refused with it, so the page shows the reason rather than a drawing of nothing.
    /// </summary>
    [Fact]
    public void ImpossibleParameters_AreRefusedRatherThanLoaded()
    {
        LatheViewModel wizard = Wizard;

        wizard.SelectOperationCommand.Execute("Grooving");
        wizard.ToolWidth = 3;
        wizard.GrooveWidth = 2;

        wizard.CanLoad.Should().BeFalse();
        wizard.Error.Should().NotBeEmpty("the wizard says why, in the operator's own language");
        wizard.Preview.IsValid.Should().BeFalse("the picture is refused with the program");
        wizard.LoadIntoJobCommand.CanExecute(null).Should().BeFalse();

        wizard.GrooveWidth = 6;

        wizard.CanLoad.Should().BeTrue();
        wizard.Error.Should().BeEmpty();
        wizard.Preview.IsValid.Should().BeTrue();
    }

    /// <summary>
    /// Loading hands the generated program to the job, and that is all it does to the machine: the
    /// program becomes the loaded one — named, counted, ready to start — and nothing has moved.
    /// </summary>
    /// <remarks>
    /// This is the contract that lets the wizard stay out of the sending path: the listing, the toolpath
    /// and the main screen's cycle start all read the job runner, so a generated program is reviewed and
    /// started exactly the way a file is.
    /// </remarks>
    [Fact]
    public void LoadingIntoTheJob_PutsTheProgramInTheRunner_AndNamesIt()
    {
        LatheViewModel wizard = Wizard;
        IJobRunner runner = _services.GetRequiredService<IJobRunner>();
        JobViewModel job = _services.GetRequiredService<JobViewModel>();

        wizard.SelectOperationCommand.Execute("Turning");
        wizard.Length = 40;
        string shown = wizard.Program;

        wizard.LoadIntoJobCommand.Execute(null);

        runner.Lines.Should().Equal(shown.Split(Environment.NewLine),
            "the job holds exactly the program the wizard showed");
        runner.ProgramName.Should().Contain(wizard.OperationName, "the job bar names what is loaded");
        runner.State.Should().Be(JobState.Idle, "loading is not starting: the machine has not moved");

        job.TotalLines.Should().Be(runner.TotalLines);
        job.FileName.Should().Contain(wizard.OperationName);
        job.CanStart.Should().BeTrue("a generated program is started like a file");
        wizard.Status.Should().NotBeEmpty("the wizard says where the program went");
    }

    /// <summary>
    /// Loading also asks the shell for the main screen, so the operator lands where the program is run
    /// instead of staying on the wizard wondering where it went.
    /// </summary>
    [Fact]
    public void LoadingIntoTheJob_AsksTheShellForTheMainScreen()
    {
        LatheViewModel wizard = Wizard;
        IShellNavigation navigation = _services.GetRequiredService<IShellNavigation>();
        bool asked = false;

        navigation.MainScreenRequested += (_, _) => asked = true;

        wizard.LoadIntoJobCommand.Execute(null);

        asked.Should().BeTrue("the wizard hands the operator to the screen that runs the program");
    }

    /// <summary>
    /// The sizes are edited where the drawing shows them: each box is placed on the dimension the
    /// preview drew for its parameter, and a size the operation draws no dimension for has no box.
    /// </summary>
    [Fact]
    public void TheDimensionBoxes_ArePlacedOnTheSizesTheOperationDraws()
    {
        LatheViewModel wizard = Wizard;

        wizard.SelectOperationCommand.Execute("Turning");

        wizard.DimensionFields.Single(f => f.Field == LatheField.StockDiameter).IsPlaced.Should().BeTrue();
        wizard.DimensionFields.Single(f => f.Field == LatheField.Length).IsPlaced.Should().BeTrue();
        wizard.DimensionFields.Single(f => f.Field == LatheField.EndDiameter).IsPlaced.Should().BeTrue();
        wizard.DimensionFields.Single(f => f.Field == LatheField.Depth).IsPlaced.Should().BeFalse(
            "a turn has no face depth to measure");

        // A box edits the parameter it sits on, and the wizard rebuilds from it.
        wizard.DimensionFields.Single(f => f.Field == LatheField.Length).Value = "35";

        wizard.Length.Should().Be(35);
        wizard.Program.Should().Contain("over 35");
    }

    /// <summary>
    /// A box puts back a value it cannot read, so what the operator is looking at is what the wizard
    /// holds rather than text that means nothing.
    /// </summary>
    [Fact]
    public void ABox_PutsBackAValueItCannotRead()
    {
        LatheViewModel wizard = Wizard;
        LatheFieldViewModel stock = wizard.DimensionFields.Single(f => f.Field == LatheField.StockDiameter);

        stock.Value = "not a number";

        wizard.StockDiameter.Should().Be(40, "the wizard keeps what it had");
        stock.Value.Should().Be("40", "and the box is put back to it");
    }
}
