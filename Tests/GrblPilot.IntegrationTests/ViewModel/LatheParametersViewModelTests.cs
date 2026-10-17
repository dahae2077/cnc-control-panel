using GrblPilot.Core.Lathe;
using GrblPilot.UI.Features.Lathe;
using Microsoft.Extensions.DependencyInjection;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The console's numbers on their own: the parameters they add up to, which of them count as a change
/// to the program, and what a material or a thread fills in.
/// </summary>
public sealed class LatheParametersViewModelTests : IDisposable
{
    private readonly ServiceProvider _services = SharedComposition.Create().BuildServiceProvider();

    public void Dispose() => _services.Dispose();

    private LatheParametersViewModel Numbers => _services.GetRequiredService<LatheParametersViewModel>();

    /// <summary>What is on the boxes is what the program is written from.</summary>
    [Fact]
    public void TheBoxes_AreTheParametersTheProgramIsWrittenFrom()
    {
        LatheParametersViewModel numbers = Numbers;

        numbers.StockDiameter = 30;
        numbers.Feed = 120;
        numbers.Depth = 2.5;
        numbers.SpindleMode = SpindleSpeedMode.ConstantSurface;
        numbers.ThreadPasses = 6;

        LatheParameters parameters = numbers.Parameters;

        parameters.StockDiameter.Should().Be(30);
        parameters.FeedRate.Should().Be(120);
        parameters.Depth.Should().Be(2.5);
        parameters.SpindleMode.Should().Be(SpindleSpeedMode.ConstantSurface);
        parameters.ThreadPasses.Should().Be(6);
    }

    /// <summary>
    /// A number a cut or a program is made of says so, so the console catches up with it; one that no
    /// program reads — a move's axis, a note being typed — wakes nothing.
    /// </summary>
    [Fact]
    public void ANumberAProgramIsMadeOf_SaysSo_AndOneThatIsNot_DoesNot()
    {
        LatheParametersViewModel numbers = Numbers;
        int changes = 0;

        numbers.Changed += (_, _) => changes++;

        numbers.Feed = 150;
        changes.Should().Be(1, "the feed is written into every cut");

        numbers.MoveX = "44";
        numbers.CommentText = "a note";
        numbers.ActionRpm = 900;
        changes.Should().Be(1, "none of these is read into a program until a press makes a step of it");
    }

    /// <summary>
    /// A script or a kept job writes every box at once, and that is one change to the console rather
    /// than one per box — twenty-six rebuilds of one program would be twenty-six answers to one change.
    /// </summary>
    [Fact]
    public void ApplyingAWholeSet_SaysItOnce()
    {
        LatheParametersViewModel numbers = Numbers;
        int changes = 0;

        numbers.Changed += (_, _) => changes++;

        numbers.Apply(new LatheParameters { StockDiameter = 25, FeedRate = 90, Length = 12 });

        changes.Should().Be(1);
        numbers.StockDiameter.Should().Be(25);
        numbers.Feed.Should().Be(90);
        numbers.Length.Should().Be(12);
    }

    /// <summary>A material sets its own speeds, and the console says which ones it took.</summary>
    [Fact]
    public void AMaterial_SetsItsSpeeds_AndIsSaidBack()
    {
        LatheParametersViewModel numbers = Numbers;
        LatheMaterialPreset material = numbers.Materials[0];
        string? status = null;
        string? said = null;

        numbers.StatusChanged += (_, text) => status = text;
        numbers.Announcement += (_, text) => said = text;

        numbers.SelectedMaterial = material;

        numbers.SurfaceSpeed.Should().Be(material.SurfaceSpeed);
        numbers.Feed.Should().Be(material.FeedRate);
        numbers.StepDown.Should().Be(material.StepDown);
        status.Should().Contain(material.Name);
        said.Should().Be(status, "picking one from the list is answered by the talk as well");
    }

    /// <summary>A thread fills the sizes its step reads, so nobody has to remember a pitch.</summary>
    [Fact]
    public void AThread_FillsItsSizeAndPitch()
    {
        LatheParametersViewModel numbers = Numbers;
        LatheThread thread = numbers.Threads[0];

        numbers.SelectedThread = thread;

        numbers.TargetDiameter.Should().Be(thread.Diameter);
        numbers.Pitch.Should().Be(thread.Pitch);
    }

    /// <summary>The spindle mode's own members move with it, so the radios show the one in force.</summary>
    [Fact]
    public void ChoosingASpindleMode_MovesItsRadios()
    {
        LatheParametersViewModel numbers = Numbers;

        numbers.SelectSpindleModeCommand.Execute("ConstantSurface");

        numbers.SpindleMode.Should().Be(SpindleSpeedMode.ConstantSurface);
        numbers.IsConstantSurface.Should().BeTrue();
        numbers.IsFixedSpeed.Should().BeFalse();

        numbers.SelectSpindleModeCommand.Execute("Nonsense");
        numbers.SpindleMode.Should().Be(SpindleSpeedMode.ConstantSurface, "a mode that is not one changes nothing");
    }
}
