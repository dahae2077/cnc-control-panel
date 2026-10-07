/*
 * LatheMachineViewModelTests.cs - part of ioSender integration tests
 *
 * The console's machine view against the real composition: the bar that is chucked, the cuts taken off
 * it, the controller's own stroke, and where the tool is drawn.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Lathe;
using GrblPilot.Core.Machine;
using GrblPilot.UI.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// What the machine view draws, and what it is drawn from.
/// </summary>
/// <remarks>
/// The picture is built from the controller's reports and the machine's own settings, so the two are
/// exercised here where they matter: a report with no UI thread (the dispatcher is immediate), and the
/// travel limits the controller's <c>$130</c>/<c>$132</c> end up in. Actually jogging the machine is a
/// UI scenario; this is the arithmetic and the wiring.
/// </remarks>
public sealed class LatheMachineViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LatheMachineViewModel Machine => _services.GetRequiredService<LatheMachineViewModel>();

    /// <summary>Nothing is set up until a bar is chucked: the console opens on an empty machine.</summary>
    [Fact]
    public void BeforeABar_TheMachineIsEmpty()
    {
        LatheMachineViewModel machine = Machine;

        machine.HasStock.Should().BeFalse();
        machine.Scene.HasMaterial.Should().BeFalse();
        machine.CutsTaken.Should().Be(0);
        machine.HasStroke.Should().BeFalse("nothing has told us how big the machine is yet");
        machine.StrokeText.Should().BeEmpty();
    }

    /// <summary>Chucking a bar is what the picture draws from then on.</summary>
    [Fact]
    public void ABarOfTheSizesOnScreen_GoesIntoTheChuck()
    {
        LatheMachineViewModel machine = Machine;

        machine.Update(null, new LatheParameters { StockDiameter = 30, StockLength = 80 });

        machine.AddStock().Should().BeTrue();
        machine.HasStock.Should().BeTrue();
        machine.Scene.HasMaterial.Should().BeTrue();
        machine.Scene.Material.BackZ.Should().Be(-80, "the bar sticks 80 mm out of the jaws");
        machine.Scene.Material.FreeZ.Should().Be(0, "Z0 is its free end");
        machine.Scene.Material.DiameterAt(-40).Should().Be(30);
    }

    /// <summary>A bar of no size is not a bar, and the console says so rather than drawing one.</summary>
    [Fact]
    public void ABarOfNoSize_IsRefused()
    {
        LatheMachineViewModel machine = Machine;

        machine.Update(null, new LatheParameters { StockDiameter = 0, StockLength = 80 });
        machine.AddStock().Should().BeFalse("a bar with no diameter cannot be drawn or cut");
        machine.HasStock.Should().BeFalse();

        machine.Update(null, new LatheParameters { StockDiameter = 30, StockLength = 0 });
        machine.AddStock().Should().BeFalse("nor one with no length");
        machine.HasStock.Should().BeFalse();
    }

    /// <summary>The bar follows the sizes on screen: a bigger diameter is the bigger bar in the chuck.</summary>
    [Fact]
    public void ChangingTheSizes_ChangesTheBarInTheChuck()
    {
        LatheMachineViewModel machine = Machine;

        machine.Update(null, new LatheParameters { StockDiameter = 30, StockLength = 80 });
        machine.AddStock();

        machine.Update(null, new LatheParameters { StockDiameter = 45, StockLength = 80 });

        machine.Scene.Material.DiameterAt(-40).Should().Be(45,
            "the picture shows the bar that is in the chuck now, not the one it was");
    }

    /// <summary>Taking the bar out leaves the machine empty again — and forgets what was cut off it.</summary>
    [Fact]
    public void TakingTheBarOut_EmptiesTheMachine()
    {
        LatheMachineViewModel machine = Machine;

        machine.Update(null, new LatheParameters { StockDiameter = 30, StockLength = 80 });
        machine.AddStock();
        machine.Take(LatheStep.Facing(2));

        machine.RemoveStock();

        machine.HasStock.Should().BeFalse();
        machine.Scene.HasMaterial.Should().BeFalse();
        machine.CutsTaken.Should().Be(0, "the cuts belonged to the bar that was in the chuck");
    }

    /// <summary>
    /// A cut that has been taken is on the bar: this is what makes the console interactive rather than
    /// a picture of a plan.
    /// </summary>
    [Fact]
    public void ACutThatHasBeenTaken_IsOnTheBar()
    {
        LatheMachineViewModel machine = Machine;

        machine.Update(null, new LatheParameters { StockDiameter = 40, StockLength = 60 });
        machine.AddStock();

        machine.Take(LatheStep.Facing(2));
        machine.Take(LatheStep.Turning(20, 20, 30));

        machine.CutsTaken.Should().Be(2);
        machine.Scene.Material.FreeZ.Should().Be(-2, "the face is where the facing pass left it");
        machine.Scene.Material.DiameterAt(-15).Should().Be(20, "and the turn is on it as well");
    }

    /// <summary>A step that cuts nothing is not counted as a cut: the count says what was cut.</summary>
    [Fact]
    public void AStepThatCutsNothing_IsNotACut()
    {
        LatheMachineViewModel machine = Machine;

        machine.Update(null, new LatheParameters { StockDiameter = 40, StockLength = 60 });
        machine.AddStock();

        machine.Take(LatheStep.Rapid(44, 2));
        machine.Take(LatheStep.SpindleOn(800));
        machine.Take(LatheStep.Dwell(1));
        machine.Take(LatheStep.Comment("check the chuck"));

        machine.CutsTaken.Should().Be(0);
        machine.Scene.Material.FreeZ.Should().Be(0, "nothing was taken off");
    }

    /// <summary>
    /// The chosen action draws dashed where the press would leave the bar, so the operator sees what
    /// the next press does before pressing it.
    /// </summary>
    [Fact]
    public void TheChosenAction_DrawsTheLineItAimsAt()
    {
        LatheMachineViewModel machine = Machine;

        machine.Update(LatheOperation.Turning, new LatheParameters
        {
            StockDiameter = 40, StockLength = 60, StartDiameter = 20, EndDiameter = 20, Length = 30,
        });
        machine.AddStock();

        machine.Scene.HasTarget.Should().BeTrue();
        machine.Scene.Dimensions.Should().NotBeEmpty("the sizes the cut is judged by are on it");

        // A move cuts nothing, so there is no line to aim at.
        machine.Update(null, new LatheParameters { StockDiameter = 40, StockLength = 60 });
        machine.Scene.HasTarget.Should().BeFalse();
        machine.Scene.Dimensions.Should().BeEmpty();
    }

    /// <summary>
    /// The controller's own stroke reaches the picture, and the tool is drawn where it reports. This is
    /// what makes the view react to the DRO and to jogging: both arrive as status reports.
    /// </summary>
    [Fact]
    public void AStatusReport_PlacesTheToolAndSizesTheMachine()
    {
        LatheMachineViewModel machine = Machine;
        IMachineState model = _services.GetRequiredService<IMachineState>();

        machine.Update(null, new LatheParameters { StockDiameter = 40, StockLength = 60 });
        machine.AddStock();

        // The travel limits are what the controller answers with when it is asked for $130 and $132.
        model.SetMaxTravel(new Point6D { X = 90, Z = 250 });

        machine.Follow(new GrblStateReport { WorkPosition = new Point6D { X = 20, Z = -5 } });

        machine.Scene.Tool!.Diameter.Should().Be(20,
            "an X of 20 is a diameter — the number the operator reads off the DRO");
        machine.Scene.Tool!.Z.Should().Be(-5);
        machine.HasStroke.Should().BeTrue();
        machine.Scene.Travel.Cross.Should().Be(90, "the cross slide's stroke is the controller's $130");
        machine.Scene.Travel.Bed.Should().Be(250, "and the bed's is $132");
        machine.StrokeText.Should().Contain("90").And.Contain("250");
    }

    /// <summary>Another report moves the tool again: the picture follows the machine.</summary>
    [Fact]
    public void ASecondReport_MovesTheToolOn()
    {
        LatheMachineViewModel machine = Machine;

        machine.Update(null, new LatheParameters { StockDiameter = 40, StockLength = 60 });
        machine.AddStock();

        machine.Follow(new GrblStateReport { WorkPosition = new Point6D { X = 40, Z = 2 } });
        machine.Follow(new GrblStateReport { WorkPosition = new Point6D { X = 18, Z = -12 } });

        machine.Scene.Tool!.Diameter.Should().Be(18);
        machine.Scene.Tool!.Z.Should().Be(-12);
    }
}
