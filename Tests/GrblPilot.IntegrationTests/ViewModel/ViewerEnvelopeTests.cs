using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.Machine;
using GrblPilot.UI.Features.Viewer;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// Pins the machine's reach as the viewport draws it: nothing until the controller reports travel, and
/// then the box the axes can reach from Grbl's own origin.
/// </summary>
public class ViewerEnvelopeTests
{
    private static ViewerEnvelope Create(out IMachineState machine)
    {
        machine = Substitute.For<IMachineState>();
        return new ViewerEnvelope(machine);
    }

    [Fact]
    public void IsUnknownUntilTheMachineReportsTravel()
    {
        ViewerEnvelope envelope = Create(out _);

        envelope.IsKnown.Should().BeFalse();
        envelope.Box.Should().BeNull();
    }

    [Fact]
    public void IsTheReachableBoxUnderGrblsOrigin()
    {
        // Grbl homes to the front-left corner on top of the travel: X/Y reach forward, Z reaches down, so
        // the box runs from (0, 0, -travelZ) to (travelX, travelY, 0).
        ViewerEnvelope envelope = Create(out IMachineState machine);
        machine.MaxTravel.Returns(new Point6D { X = 300d, Y = 200d, Z = 80d });

        GcodeBoundingBox box = envelope.Box!;

        ((double)box.Min[0]).Should().Be(0d);
        ((double)box.Max[0]).Should().Be(300d);
        ((double)box.Min[1]).Should().Be(0d);
        ((double)box.Max[1]).Should().Be(200d);
        ((double)box.Min[2]).Should().Be(-80d);
        ((double)box.Max[2]).Should().Be(0d);
    }

    [Fact]
    public void FollowsTheLimitsWhenTheyChange()
    {
        ViewerEnvelope envelope = Create(out IMachineState machine);
        machine.MaxTravel.Returns(new Point6D { X = 100d });

        ((double)envelope.Box!.Max[0]).Should().Be(100d);

        machine.MaxTravel.Returns(new Point6D { X = 400d });

        ((double)envelope.Box!.Max[0]).Should().Be(400d);
    }

    [Fact]
    public void IsBuiltOncePerSetOfLimits()
    {
        // The renderer asks for the box every frame, and the same limits have to answer with the same box
        // rather than build one per frame.
        ViewerEnvelope envelope = Create(out IMachineState machine);
        machine.MaxTravel.Returns(new Point6D { X = 300d, Y = 200d, Z = 80d });

        GcodeBoundingBox? first = envelope.Box;

        envelope.Box.Should().BeSameAs(first);
    }

    [Fact]
    public void ForgetsTheBoxWhenTheMachineStopsReportingTravel()
    {
        ViewerEnvelope envelope = Create(out IMachineState machine);
        machine.MaxTravel.Returns(new Point6D { X = 300d });
        envelope.IsKnown.Should().BeTrue();

        machine.MaxTravel.Returns(new Point6D());

        envelope.IsKnown.Should().BeFalse("a controller that reports no travel has no reach to draw");
        envelope.Box.Should().BeNull();
    }
}
