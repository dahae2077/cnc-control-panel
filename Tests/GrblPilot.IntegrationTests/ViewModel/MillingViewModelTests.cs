using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Milling;
using GrblPilot.UI.Services;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The milling wizard against the real composition: the parameters it is handed, the picture and the
/// program they show, and what becomes of the job when that program is loaded into it.
/// </summary>
/// <remarks>
/// The runner is the real one (<c>JobRunner</c>), so "loaded into the job" is checked where it matters —
/// the lines the sender would stream, and the job bar that has to name them.
/// </remarks>
public sealed class MillingViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private MillingViewModel Wizard => _services.GetRequiredService<MillingViewModel>();

    [Fact]
    public void TheWizard_StartsWithAProgramItCanLoad()
    {
        MillingViewModel wizard = Wizard;

        wizard.Operation.Should().Be(MillingOperation.Face, "facing is what a job starts with");
        wizard.IsFace.Should().BeTrue();
        wizard.NeedsStepOver.Should().BeTrue("a facing pass steps over between passes");
        wizard.NeedsPeck.Should().BeFalse("only a drilling pecks");
        wizard.Error.Should().BeEmpty();
        wizard.CanLoad.Should().BeTrue();
        wizard.Summary.Should().NotBeNullOrWhiteSpace("the operator sees what the program will do");
        wizard.Program.Should().Contain("G21").And.Contain("M30");
    }

    /// <summary>
    /// The picture and the program are the promise: what is on screen is what will run. Changing a number
    /// has to rebuild both, or the operator approves one cut and makes another.
    /// </summary>
    [Fact]
    public void ChangingANumber_RebuildsThePictureAndTheProgram()
    {
        MillingViewModel wizard = Wizard;
        string before = wizard.Program;

        wizard.Width = 20;

        wizard.Program.Should().NotBe(before);
        wizard.Program.Should().Contain("face 20x50", "the width is in the program's own description");
        wizard.Preview.IsValid.Should().BeTrue();
        wizard.Preview.Dimensions.Single(d => d.Field == MillingField.Width).Value.Should().Be(20);
    }

    /// <summary>
    /// The picture is a series of depth levels, and the sizes are edited where the drawing shows them:
    /// each box sits on the dimension line the preview drew for its parameter.
    /// </summary>
    [Fact]
    public void ThePicture_IsASeriesOfLevels_WithABoxOnEverySizeItDraws()
    {
        MillingViewModel wizard = Wizard;

        wizard.Preview.IsValid.Should().BeTrue();
        wizard.Preview.Stages[0].Kind.Should().Be(MillingStageKind.Stock);
        wizard.Steps.Should().HaveCount(wizard.Preview.Stages.Count);
        wizard.Steps[0].Number.Should().Be(1, "the steps are counted from one");
        wizard.Steps[^1].Index.Should().Be(wizard.LastStepIndex, "the last step is the finished work");

        wizard.DimensionFields.Single(f => f.Field == MillingField.Width).IsPlaced.Should().BeTrue();
        wizard.DimensionFields.Single(f => f.Field == MillingField.Height).IsPlaced.Should().BeTrue();
        wizard.DimensionFields.Single(f => f.Field == MillingField.Depth).IsPlaced.Should().BeTrue();
        wizard.DimensionFields.Single(f => f.Field == MillingField.Diameter).IsPlaced.Should().BeFalse(
            "a facing pass has no hole to measure");

        // A box edits the parameter it sits on, and the wizard rebuilds from it.
        wizard.DimensionFields.Single(f => f.Field == MillingField.Width).Value = "42";

        wizard.Width.Should().Be(42);
        wizard.Program.Should().Contain("face 42x50");
    }

    /// <summary>
    /// The operation decides which numbers the drawing asks for, and the flags the cut settings hang off.
    /// </summary>
    [Fact]
    public void ChoosingAnOperation_ChangesTheProgramAndWhatIsAsked()
    {
        MillingViewModel wizard = Wizard;

        wizard.SelectOperationCommand.Execute("CircularPocket");

        wizard.Operation.Should().Be(MillingOperation.CircularPocket);
        wizard.IsCircularPocket.Should().BeTrue();
        wizard.Program.Should().Contain("round pocket 20").And.Contain("G2", "a hole is bored with arcs");
        wizard.DimensionFields.Single(f => f.Field == MillingField.Diameter).IsPlaced.Should().BeTrue();

        wizard.SelectOperationCommand.Execute("Slot");

        wizard.IsSlot.Should().BeTrue();
        wizard.NeedsStepOver.Should().BeFalse("a slot is one straight cut, with nothing to step over");
        wizard.Program.Should().Contain("slot 30 long");
        wizard.DimensionFields.Single(f => f.Field == MillingField.SlotLength).IsPlaced.Should().BeTrue();

        wizard.SelectOperationCommand.Execute("Contour");
        wizard.IsContour.Should().BeTrue();
        wizard.Program.Should().Contain("contour 100x50");

        wizard.SelectOperationCommand.Execute("Drill");
        wizard.IsDrill.Should().BeTrue();
        wizard.NeedsPeck.Should().BeTrue("only a drilling pecks");
        wizard.Program.Should().Contain("drill Ø6 deep 2");

        wizard.SelectOperationCommand.Execute("RectangularPocket");
        wizard.Program.Should().Contain("pocket 100x50");
    }

    [Fact]
    public void SelectingSomethingThatIsNotAnOperation_LeavesTheWizardAlone()
    {
        MillingViewModel wizard = Wizard;
        string before = wizard.Program;

        wizard.SelectOperationCommand.Execute("Nonsense");
        wizard.SelectOperationCommand.Execute("-1");
        wizard.SelectOperationCommand.Execute(null);

        wizard.Operation.Should().Be(MillingOperation.Face);
        wizard.Program.Should().Be(before);
    }

    /// <summary>
    /// Parameters that cannot be cut are refused with a reason instead of being loaded, and the picture is
    /// refused with them, so the page shows the reason rather than a drawing of nothing.
    /// </summary>
    [Fact]
    public void ImpossibleParameters_AreRefusedRatherThanLoaded()
    {
        MillingViewModel wizard = Wizard;

        wizard.SelectOperationCommand.Execute("CircularPocket");
        wizard.ToolDiameter = 6;
        wizard.Diameter = 5;

        wizard.CanLoad.Should().BeFalse();
        wizard.Error.Should().NotBeEmpty("the wizard says why, in the operator's own language");
        wizard.Preview.IsValid.Should().BeFalse("the picture is refused with the program");
        wizard.LoadIntoJobCommand.CanExecute(null).Should().BeFalse();

        wizard.Diameter = 20;

        wizard.CanLoad.Should().BeTrue();
        wizard.Error.Should().BeEmpty();
        wizard.Preview.IsValid.Should().BeTrue();
    }

    /// <summary>
    /// Loading hands the generated program to the job, and that is all it does: the program becomes the
    /// loaded one — named, counted, ready to start — and the machine has not moved.
    /// </summary>
    /// <remarks>
    /// This is the contract that lets the wizard stay out of the sending path: the listing, the toolpath
    /// and the main screen's cycle start all read the job runner, so a generated program is reviewed and
    /// started exactly the way a file is.
    /// </remarks>
    [Fact]
    public void LoadingIntoTheJob_PutsTheProgramInTheRunner_AndNamesIt()
    {
        MillingViewModel wizard = Wizard;
        IJobRunner runner = _services.GetRequiredService<IJobRunner>();
        JobViewModel job = _services.GetRequiredService<JobViewModel>();

        wizard.Width = 20;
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
        MillingViewModel wizard = Wizard;
        IShellNavigation navigation = _services.GetRequiredService<IShellNavigation>();
        bool asked = false;

        navigation.MainScreenRequested += (_, _) => asked = true;

        wizard.LoadIntoJobCommand.Execute(null);

        asked.Should().BeTrue("the wizard hands the operator to the screen that runs the program");
    }
}
