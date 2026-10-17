using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The palette on its own: the numbers an action reads, the step it makes of them, the figure it draws,
/// and the presses that add a step or change one already stacked.
/// </summary>
public sealed class LathePaletteViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LathePaletteViewModel Palette => _services.GetRequiredService<LathePaletteViewModel>();

    private LatheParametersViewModel Numbers => _services.GetRequiredService<LatheParametersViewModel>();

    private LatheSequenceViewModel Sequence => _services.GetRequiredService<LatheSequenceViewModel>();

    /// <summary>Which numbers an action reads follows from the action, so the page offers only those.</summary>
    [Fact]
    public void TheNumbersAnActionReads_FollowFromTheAction()
    {
        LathePaletteViewModel palette = Palette;

        palette.SelectActionCommand.Execute("Turning");
        palette.NeedsMove.Should().BeFalse();
        palette.NeedsStartDiameter.Should().BeTrue();
        palette.NeedsEndDiameter.Should().BeTrue();
        palette.NeedsDepth.Should().BeFalse();
        palette.IsCut.Should().BeTrue();

        palette.SelectActionCommand.Execute("Rapid");
        palette.NeedsMove.Should().BeTrue();
        palette.IsCut.Should().BeFalse("a move cuts nothing, so there is no figure");

        palette.SelectActionCommand.Execute("Grooving");
        palette.NeedsGrooveWidth.Should().BeTrue();
        palette.NeedsEndDiameter.Should().BeFalse();
    }

    /// <summary>The step is the action written down with the numbers on screen.</summary>
    [Fact]
    public void TheStep_IsTheActionWrittenDownWithTheNumbers()
    {
        LathePaletteViewModel palette = Palette;

        palette.SelectActionCommand.Execute("Turning");
        Numbers.StartDiameter = 20;
        Numbers.EndDiameter = 16;
        Numbers.Length = 30;

        palette.Build().Should().Be(LatheStep.Turning(20, 16, 30));

        palette.SelectActionCommand.Execute("Rapid");
        Numbers.MoveX = "44";
        Numbers.MoveZ = string.Empty;

        palette.Build().Should().Be(LatheStep.Rapid(44, null), "an empty box leaves that axis where it is");
    }

    /// <summary>A move that names no axis would do nothing, so the press is refused with a word.</summary>
    [Fact]
    public void AMoveWithNoAxis_IsRefusedWithAWord()
    {
        LathePaletteViewModel palette = Palette;
        string? status = null;

        palette.StatusChanged += (_, text) => status = text;

        palette.SelectActionCommand.Execute("Feed");
        Numbers.MoveX = string.Empty;
        Numbers.MoveZ = string.Empty;

        palette.TryBuild().Should().BeNull();
        status.Should().Contain("X", "the operator is told what the move is missing");
    }

    /// <summary>
    /// Editing loads a step's own numbers and nothing else: editing a pause must not blank the
    /// diameters a turn was set up with.
    /// </summary>
    [Fact]
    public void LoadingAStep_TouchesOnlyTheNumbersItReads()
    {
        LathePaletteViewModel palette = Palette;

        Numbers.StartDiameter = 14;
        Numbers.Length = 25;

        palette.Load(LatheStep.Dwell(3));

        palette.Action.Should().Be(LatheStepType.Dwell);
        Numbers.DwellSeconds.Should().Be(3);
        Numbers.StartDiameter.Should().Be(14, "a pause names no diameter");
        Numbers.Length.Should().Be(25);

        palette.Load(LatheStep.Turning(20, 16, 30));

        Numbers.StartDiameter.Should().Be(20);
        Numbers.EndDiameter.Should().Be(16);
        Numbers.Length.Should().Be(30);
    }

    /// <summary>The add press stacks the step, and the program follows it.</summary>
    [Fact]
    public void TheAddPress_StacksTheStep()
    {
        LathePaletteViewModel palette = Palette;

        palette.SelectActionCommand.Execute("Facing");
        Numbers.Depth = 2;
        palette.AddStepCommand.Execute(null);

        Sequence.Count.Should().Be(1);
        Sequence.Steps[0].Step.Should().Be(LatheStep.Facing(2));
    }

    /// <summary>A step is changed where it stands: applied it replaces that row, cancelled it is as it was.</summary>
    [Fact]
    public void EditingAStep_ChangesThatRowInPlace()
    {
        LathePaletteViewModel palette = Palette;

        palette.SelectActionCommand.Execute("Dwell");
        Numbers.DwellSeconds = 1;
        palette.AddStepCommand.Execute(null);

        palette.EditStepCommand.Execute(Sequence.Steps[0]);
        palette.IsEditing.Should().BeTrue();
        palette.ApplyEditCommand.CanExecute(null).Should().BeTrue();

        Numbers.DwellSeconds = 4;
        palette.ApplyEditCommand.Execute(null);

        palette.IsEditing.Should().BeFalse();
        palette.ApplyEditCommand.CanExecute(null).Should().BeFalse("nothing is being edited any more");
        Sequence.Steps[0].Step.Should().Be(LatheStep.Dwell(4));

        palette.EditStepCommand.Execute(Sequence.Steps[0]);
        Numbers.DwellSeconds = 9;
        palette.CancelEditCommand.Execute(null);

        Sequence.Steps[0].Step.Should().Be(LatheStep.Dwell(4), "cancelling leaves the step as it was");
    }

    /// <summary>
    /// The figure is drawn from the same numbers the step is, and each size of it is a box on the
    /// drawing — placed while the action measures it, off the drawing while it does not.
    /// </summary>
    [Fact]
    public void TheFigure_CarriesABoxOnEverySizeTheActionMeasures()
    {
        LathePaletteViewModel palette = Palette;

        palette.SelectActionCommand.Execute("Turning");
        Numbers.StockDiameter = 30;

        palette.Preview.IsValid.Should().BeTrue();
        palette.Preview.StockDiameter.Should().Be(30);
        palette.DimensionFields.Single(field => field.Field == LatheField.Length).IsPlaced.Should().BeTrue();
        palette.DimensionFields.Single(field => field.Field == LatheField.Depth).IsPlaced.Should().BeFalse();
        palette.LastStepIndex.Should().Be(palette.Preview.LastStageIndex);
    }

    /// <summary>A number the action reads redraws the figure and says the console has something to do.</summary>
    [Fact]
    public void ANumberTheActionReads_RedrawsTheFigure()
    {
        LathePaletteViewModel palette = Palette;
        LathePreview before = palette.Preview;
        int changes = 0;

        palette.Changed += (_, _) => changes++;

        Numbers.Length = 6;

        palette.Preview.Should().NotBeSameAs(before);
        changes.Should().Be(1, "one change to the numbers is one rebuild");
    }
}
