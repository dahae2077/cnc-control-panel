using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;
using GrblPilot.UI.Features.Job;
using GrblPilot.UI.Features.Milling;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The milling wizard against the real composition: the parameters it is handed, the program it shows,
/// and what becomes of the job when that program is loaded into it.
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
        wizard.IsRectangular.Should().BeTrue();
        wizard.IsCircularPocket.Should().BeFalse();
        wizard.Error.Should().BeEmpty();
        wizard.CanLoad.Should().BeTrue();
        wizard.Summary.Should().NotBeNullOrWhiteSpace("the operator sees what the program will do");
        wizard.Preview.Should().Contain("G21").And.Contain("M30");
    }

    /// <summary>
    /// The preview is the promise: what is on screen is what will run. Changing a number has to rebuild
    /// it, or the operator approves one program and cuts another.
    /// </summary>
    [Fact]
    public void ChangingANumber_RebuildsThePreview()
    {
        MillingViewModel wizard = Wizard;
        string before = wizard.Preview;

        wizard.Width = 20;

        wizard.Preview.Should().NotBe(before);
        wizard.Preview.Should().Contain("face 20x50", "the width is in the program's own description");
    }

    [Fact]
    public void ChoosingAnOperation_ChangesTheProgram()
    {
        MillingViewModel wizard = Wizard;

        wizard.SelectOperationCommand.Execute("CircularPocket");

        wizard.Operation.Should().Be(MillingOperation.CircularPocket);
        wizard.IsCircularPocket.Should().BeTrue();
        wizard.IsRectangular.Should().BeFalse("a round pocket is measured by its diameter");
        wizard.Preview.Should().Contain("round pocket 20").And.Contain("G2", "a hole is bored with arcs");

        wizard.SelectOperationCommand.Execute("RectangularPocket");

        wizard.Operation.Should().Be(MillingOperation.RectangularPocket);
        wizard.Preview.Should().Contain("pocket 100x50");
    }

    /// <summary>
    /// The buttons carry the operation's own name, and nothing else may move the wizard: a command
    /// parameter is text, so anything that is not one of the three operations has to be ignored.
    /// </summary>
    [Fact]
    public void SelectingSomethingThatIsNotAnOperation_LeavesTheWizardAlone()
    {
        MillingViewModel wizard = Wizard;
        string before = wizard.Preview;

        wizard.SelectOperationCommand.Execute("Nonsense");
        wizard.SelectOperationCommand.Execute("-1");
        wizard.SelectOperationCommand.Execute(null);

        wizard.Operation.Should().Be(MillingOperation.Face);
        wizard.Preview.Should().Be(before);
    }

    /// <summary>
    /// Parameters that cannot be cut are refused with a reason instead of being loaded: a program that
    /// mills nothing would sit in the job looking runnable, and the operator would start it.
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
        wizard.LoadIntoJobCommand.CanExecute(null).Should().BeFalse();

        wizard.Diameter = 20;

        wizard.CanLoad.Should().BeTrue();
        wizard.Error.Should().BeEmpty();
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
        string shown = wizard.Preview;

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
}
