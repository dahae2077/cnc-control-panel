using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The machine view on its own: the bar that is chucked, what the cuts taken so far have left of it,
/// and the fact that only cuts take anything off.
/// </summary>
public sealed class LatheMachineViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LatheMachineViewModel Machine => _services.GetRequiredService<LatheMachineViewModel>();

    private LatheParametersViewModel Numbers => _services.GetRequiredService<LatheParametersViewModel>();

    /// <summary>A console with nothing in the chuck is an empty machine, not a guessed bar.</summary>
    [Fact]
    public void TheConsoleOpensOnAnEmptyMachine()
    {
        LatheMachineViewModel machine = Machine;

        machine.HasStock.Should().BeFalse();
        machine.Scene.HasMaterial.Should().BeFalse();
        machine.HasStroke.Should().BeFalse("the controller has not said how far its slides go");
        machine.StrokeText.Should().BeEmpty();
    }

    /// <summary>A bar of the sizes on screen is chucked, and the picture draws it from then on.</summary>
    [Fact]
    public void AChuckedBar_IsDrawn_AndSaidBack()
    {
        LatheMachineViewModel machine = Machine;
        string? status = null;

        machine.StatusChanged += (_, text) => status = text;

        Numbers.StockDiameter = 30;
        Numbers.StockLength = 50;
        machine.AddStockCommand.Execute(null);

        machine.HasStock.Should().BeTrue();
        machine.Scene.HasMaterial.Should().BeTrue();
        status.Should().Contain("30").And.Contain("50", "the operator is told which bar was chucked");
    }

    /// <summary>A bar needs both sizes before it is one: nothing is chucked otherwise.</summary>
    [Fact]
    public void ABarNeedsBothSizes()
    {
        LatheMachineViewModel machine = Machine;
        string? status = null;

        machine.StatusChanged += (_, text) => status = text;

        Numbers.StockDiameter = 0;
        Numbers.StockLength = 50;
        machine.AddStockCommand.Execute(null);

        machine.HasStock.Should().BeFalse();
        status.Should().NotBeEmpty("the console says what a bar needs");
    }

    /// <summary>Taking the bar out leaves an empty machine again.</summary>
    [Fact]
    public void TakingTheBarOut_EmptiesTheMachine()
    {
        LatheMachineViewModel machine = Machine;

        Numbers.StockDiameter = 30;
        Numbers.StockLength = 50;
        machine.AddStockCommand.Execute(null);

        machine.RemoveStockCommand.Execute(null);

        machine.HasStock.Should().BeFalse();
        machine.Scene.HasMaterial.Should().BeFalse();
    }

    /// <summary>
    /// Only a cut is taken off the bar — a rapid, the spindle, a pause or a note leaves the material
    /// alone, so recording one would say more had been cut than has.
    /// </summary>
    [Fact]
    public void OnlyACut_IsTakenOffTheBar()
    {
        LatheMachineViewModel machine = Machine;
        int redraws = 0;

        Numbers.StockDiameter = 30;
        Numbers.StockLength = 50;
        machine.AddStockCommand.Execute(null);

        machine.Changed += (_, _) => redraws++;

        machine.Take(LatheStep.Rapid(30, 2));
        machine.Take(LatheStep.Dwell(1));
        redraws.Should().Be(0, "nothing was cut, so nothing changed");

        machine.Take(LatheStep.Facing(1));
        redraws.Should().Be(1);
    }

    /// <summary>
    /// A running sequence is drawn as the machine reaches each step, and a new run takes the bar from
    /// where it is — running the same program twice takes the cuts twice.
    /// </summary>
    [Fact]
    public void ASequence_IsTakenThroughStepByStep()
    {
        LatheMachineViewModel machine = Machine;
        List<LatheStepViewModel> steps =
        [
            new(LatheStep.Rapid(30, 2)),
            new(LatheStep.Facing(1)),
            new(LatheStep.Turning(20, 16, 30)),
        ];

        Numbers.StockDiameter = 30;
        Numbers.StockLength = 50;
        machine.AddStockCommand.Execute(null);

        int redraws = 0;
        machine.Changed += (_, _) => redraws++;

        machine.TakeThrough(1, steps);
        redraws.Should().Be(1, "the rapid takes nothing off; the face does");

        machine.TakeThrough(1, steps);
        redraws.Should().Be(1, "the same step is not taken twice");

        machine.TakeThrough(2, steps);
        redraws.Should().Be(2, "the turn is taken as the machine reaches it");

        machine.Restart();
        machine.TakeThrough(2, steps);
        redraws.Should().Be(4, "a new run takes the same cuts again");
    }
}
