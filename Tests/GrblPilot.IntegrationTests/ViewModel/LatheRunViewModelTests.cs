using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The console's run presses on their own: what they refuse before anything is sent, and what they
/// leave in the job when they do send something.
/// </summary>
/// <remarks>
/// Starting a program needs a controller, so the run paths themselves are covered by the UI
/// scenarios; what is checked here is the shape a press leaves behind and the refusals that happen
/// before a program is ever sent.
/// </remarks>
public sealed class LatheRunViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LatheRunViewModel Run => _services.GetRequiredService<LatheRunViewModel>();

    private LathePaletteViewModel Palette => _services.GetRequiredService<LathePaletteViewModel>();

    private LatheSequenceViewModel Sequence => _services.GetRequiredService<LatheSequenceViewModel>();

    private LatheParametersViewModel Numbers => _services.GetRequiredService<LatheParametersViewModel>();

    private IJobRunner Jobs => _services.GetRequiredService<IJobRunner>();

    /// <summary>The load press lights up with the sequence and goes dark with it.</summary>
    [Fact]
    public void TheLoadPress_FollowsTheSequence()
    {
        LatheRunViewModel run = Run;

        run.CanLoad.Should().BeFalse("an empty sequence has nothing to send");
        run.LoadIntoJobCommand.CanExecute(null).Should().BeFalse();

        Sequence.Add(LatheStep.Facing(1));
        run.RefreshCommands();

        run.CanLoad.Should().BeTrue();
        run.LoadIntoJobCommand.CanExecute(null).Should().BeTrue();
    }

    /// <summary>Running an empty sequence says so rather than sending nothing at the machine.</summary>
    [Fact]
    public async Task RunningAnEmptySequence_SaysThereIsNothingToDo()
    {
        LatheRunViewModel run = Run;
        string? status = null;

        run.StatusChanged += (_, text) => status = text;

        await run.RunAllCommand.ExecuteAsync(null);

        status.Should().NotBeEmpty();
        Jobs.Lines.Should().BeEmpty("nothing was handed to the job");
    }

    /// <summary>A move with no axis named is refused before a program is made of it.</summary>
    [Fact]
    public void ExportingAMoveWithNoAxis_IsRefused()
    {
        LatheRunViewModel run = Run;
        string? status = null;

        // A move with no axis is refused by the palette — the part that knows what a step needs — so
        // what the console shows is the palette's word about it.
        Palette.StatusChanged += (_, text) => status = text;

        Palette.SelectActionCommand.Execute("Rapid");
        Numbers.MoveX = string.Empty;
        Numbers.MoveZ = string.Empty;

        run.ExportToMainCommand.Execute(null);

        status.Should().Contain("X");
        Jobs.Lines.Should().BeEmpty();
    }

    /// <summary>A cut that cannot be made is refused with the reason, in the operator's own language.</summary>
    [Fact]
    public void ExportingACutThatCannotBeMade_SaysWhy()
    {
        LatheRunViewModel run = Run;
        string? status = null;

        run.StatusChanged += (_, text) => status = text;

        Palette.SelectActionCommand.Execute("Grooving");
        Numbers.ToolWidth = 3;
        Numbers.GrooveWidth = 2;

        run.ExportToMainCommand.Execute(null);

        status.Should().Contain("wider", "the tool is wider than the groove it is asked to cut");
        Jobs.Lines.Should().BeEmpty();
    }

    /// <summary>
    /// Loading uses the same rule as starting: it hands the job exactly the program the console shows,
    /// and it does not start it.
    /// </summary>
    [Fact]
    public void Loading_HandsTheJobTheProgramItShows()
    {
        LatheRunViewModel run = Run;

        Palette.SelectActionCommand.Execute("Facing");
        Numbers.Depth = 2;
        Sequence.Add(LatheStep.Facing(2));
        run.RefreshCommands();

        run.LoadIntoJobCommand.Execute(null);

        Jobs.Lines.Should().Contain("G0 Z-2").And.Contain("G1 X0 F200");
        Jobs.State.Should().Be(JobState.Idle, "loading is not starting");
    }
}
