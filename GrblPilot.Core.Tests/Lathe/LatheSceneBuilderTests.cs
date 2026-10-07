/*
 * LatheSceneBuilderTests.cs - part of ioSender test library
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Lathe;

namespace GrblPilot.Core.Tests.Lathe;

/// <summary>
/// The console's machine view: the bar, the cuts taken off it, the line the chosen action aims at, and
/// the machine the whole thing is drawn in.
/// </summary>
/// <remarks>
/// The picture's claim is the wizard's — what is on screen is what will run — so what is asserted here
/// is that it is built from the steps that have been <em>taken</em> and from nothing else, and that an
/// action which would remove nothing promises nothing.
/// </remarks>
public class LatheSceneBuilderTests
{
    private readonly LatheSceneBuilder _builder =
        new(new LatheMaterialBuilder(), new LathePreviewBuilder());

    private static readonly LatheStock Bar = new(40, 60);

    /// <summary>Before a bar is added there is no material, and the machine is still drawn.</summary>
    [Fact]
    public void WithNoBar_TheSceneHasNoMaterial_ButTheMachineIsThere()
    {
        LatheScene scene = _builder.Build(LatheStock.None, [], LatheOperation.Facing, new LatheParameters(),
            new LatheTool { Z = -3, Diameter = 12 }, new LatheTravel(90, 250));

        scene.HasMaterial.Should().BeFalse("nothing has been set up");
        scene.HasTool.Should().BeTrue("the controller has said where the tool is");
        scene.Tool!.Diameter.Should().Be(12, "an X of 12 is a diameter — what the DRO shows");
        scene.Travel.Bed.Should().Be(250, "the bed is as long as $132 says");
        scene.HasStroke.Should().BeTrue();
        scene.HasTarget.Should().BeFalse("there is nothing for a cut to aim at");
    }

    /// <summary>A fresh bar with no steps taken is drawn as it came off the rack.</summary>
    [Fact]
    public void ABarWithNoStepsTaken_IsDrawnAtItsStockSize()
    {
        LatheScene scene = _builder.Build(Bar, [], null, new LatheParameters(), null, LatheTravel.None);

        scene.HasMaterial.Should().BeTrue();
        scene.Material.DiameterAt(-30).Should().Be(40);
        scene.Material.FreeZ.Should().Be(0);
        scene.HasTarget.Should().BeFalse("no action is set, so there is no line to aim at");
        scene.HasTool.Should().BeFalse("the machine has not said where the tool is");
    }

    /// <summary>The chosen action draws dashed where the press would leave the bar.</summary>
    [Fact]
    public void TheChosenAction_DrawsWhatItWouldLeave()
    {
        LatheScene scene = _builder.Build(Bar, [], LatheOperation.Turning,
            new LatheParameters { StartDiameter = 20, EndDiameter = 20, Length = 30 },
            null, LatheTravel.None);

        scene.HasTarget.Should().BeTrue();
        scene.Target.Should().OnlyContain(point => point.Z <= 0, "the target is on the bar, not beside it");
        scene.Dimensions.Should().NotBeEmpty("the sizes the cut is judged by are drawn on it");

        // The bar's own diameter is measured where the bar is, not where the preview's own strip ended.
        scene.Dimensions.Single(dimension => dimension.Field == LatheField.StockDiameter)
            .Z.Should().Be(Bar.BackZ);
    }

    /// <summary>
    /// An action that would take nothing off draws no line: the bar is already the size the turn aims
    /// at, so the picture must not promise a cut that cannot be made.
    /// </summary>
    [Fact]
    public void AnActionThatRemovesNothing_DrawsNoLine()
    {
        LatheScene scene = _builder.Build(Bar, [LatheStep.Turning(20, 20, 30)], LatheOperation.Turning,
            new LatheParameters { StartDiameter = 20, EndDiameter = 20, Length = 30 },
            null, LatheTravel.None);

        scene.Material.DiameterAt(-15).Should().Be(20, "the step that was taken is on the bar");
        scene.HasTarget.Should().BeFalse("a Ø20 turn cannot cut a bar already turned to Ø20");
    }

    /// <summary>
    /// Steps are taken off the same bar in order, and the picture follows them: this is what makes the
    /// console interactive rather than a drawing of a plan.
    /// </summary>
    [Fact]
    public void TheStepsTaken_AccumulateOnTheBar()
    {
        LatheParameters settings = new();

        LatheScene justFaced = _builder.Build(Bar, [LatheStep.Facing(2)], null, settings, null, LatheTravel.None);
        justFaced.Material.FreeZ.Should().Be(-2);

        LatheScene facedAndTurned = _builder.Build(Bar,
            [LatheStep.Facing(2), LatheStep.Turning(20, 20, 30)], null, settings, null, LatheTravel.None);

        facedAndTurned.Material.FreeZ.Should().Be(-2, "the face is still where the facing left it");
        facedAndTurned.Material.DiameterAt(-15).Should().Be(20, "and the turn is on it as well");
    }

    /// <summary>The scene carries the machine's stroke through untouched, for the view to size itself by.</summary>
    [Fact]
    public void TheStroke_ReachesTheScene()
    {
        LatheScene scene = _builder.Build(Bar, [], null, new LatheParameters(), null, new LatheTravel(90, 250));

        scene.HasStroke.Should().BeTrue();
        scene.Travel.Cross.Should().Be(90);
        scene.Travel.Bed.Should().Be(250);
    }
}
