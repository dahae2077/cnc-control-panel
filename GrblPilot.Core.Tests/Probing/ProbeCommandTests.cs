using GrblPilot.Core.Probing;

namespace GrblPilot.Core.Tests.Probing;

/// <summary>
/// The lines the probing panel's four choices turn into. What is pinned here is what reaches the
/// controller: a probe is a <b>relative</b> move (that is what makes it a probe), the distance mode is
/// put back afterwards, and the failure is left to alarm.
/// </summary>
public class ProbeCommandTests
{
    [Theory]
    [InlineData(ProbeDirection.XPlus, 'X', 1, "+X")]
    [InlineData(ProbeDirection.XMinus, 'X', -1, "-X")]
    [InlineData(ProbeDirection.YPlus, 'Y', 1, "+Y")]
    [InlineData(ProbeDirection.YMinus, 'Y', -1, "-Y")]
    [InlineData(ProbeDirection.ZPlus, 'Z', 1, "+Z")]
    [InlineData(ProbeDirection.ZMinus, 'Z', -1, "-Z")]
    public void ADirection_CarriesItsAxisItsSignAndItsCode(
        ProbeDirection direction, char axis, int sign, string code)
    {
        direction.Axis().Should().Be(axis);
        direction.Sign().Should().Be(sign);
        direction.Code().Should().Be(code);
        ProbeDirections.FromCode(code).Should().Be(direction);

        // The pad's label is the code, in either case — the view passes the button's own text.
        ProbeDirections.FromCode(code.ToLowerInvariant()).Should().Be(direction);
    }

    [Fact]
    public void EveryDirection_IsListedAndCodesRoundTrip()
    {
        ProbeDirections.All.Should().HaveCount(6).And.OnlyHaveUniqueItems();

        foreach (ProbeDirection direction in ProbeDirections.All)
            ProbeDirections.FromCode(direction.Code()).Should().Be(direction);

        ProbeDirections.FromCode("+A").Should().BeNull("the pad has no rotary keys");
        ProbeDirections.FromCode(null).Should().BeNull();
    }

    [Theory]
    [InlineData(ProbeDirection.ZMinus, "Z-10")]
    [InlineData(ProbeDirection.ZPlus, "Z10")]
    [InlineData(ProbeDirection.XMinus, "X-0.5")]
    public void AnAxisWord_TakesItsSignFromTheDirection(ProbeDirection direction, string word) =>
        direction.AxisWord(word.EndsWith('5') ? 0.5 : 10).Should().Be(word);

    [Fact]
    public void ATouchProbe_IsSentRelative_FiftyMillimetresAMinute()
    {
        string line = ProbeCommand.Build(new ProbeRequest(ProbeDirection.ZMinus, 10, 50));

        line.Should().Be("G91 G38.2 Z-10 F50",
            "a probe travels a distance from where the machine stands, not to a coordinate");

        ProbeCommand.AbsoluteDistanceMode.Should().Be("G90",
            "and the sender puts the modal distance mode back, or the next program runs relative");
    }

    [Fact]
    public void AReleaseProbe_IsSentAsG384()
    {
        ProbeCommand.KindWord(ProbeKind.Away).Should().Be("G38.4");
        ProbeCommand.KindWord(ProbeKind.Toward).Should().Be("G38.2");

        ProbeCommand.Build(new ProbeRequest(ProbeDirection.ZPlus, 5, 25.5, ProbeKind.Away))
            .Should().Be("G91 G38.4 Z5 F25.5");
    }

    [Fact]
    public void AFractionalProbe_IsWrittenWithADotOnEveryCulture()
    {
        // The controller reads C, not the operator's locale: a comma here would be "Z-0,5".
        ProbeCommand.Build(new ProbeRequest(ProbeDirection.XMinus, 0.5, 12.5))
            .Should().Be("G91 G38.2 X-0.5 F12.5");
    }

    [Fact]
    public void AProbeWithNoTravelOrNoFeed_IsRefused()
    {
        new ProbeRequest(ProbeDirection.ZMinus, 10, 50).IsValid.Should().BeTrue();
        new ProbeRequest(ProbeDirection.ZMinus, 0, 50).IsValid.Should().BeFalse();
        new ProbeRequest(ProbeDirection.ZMinus, 10, 0).IsValid.Should().BeFalse();
    }

    [Fact]
    public void AWorkZero_IsSetInTheActiveCoordinateSystem()
    {
        WorkZeroCommand.Build(ProbeDirection.ZMinus, 10).Should().Be("G10 L20 P0 Z10",
            "P0 is the coordinate system the operator is working in");

        WorkZeroCommand.Build(ProbeDirection.XMinus, 3, coordinateSystem: 2).Should().Be("G10 L20 P2 X3");
        WorkZeroCommand.Build(ProbeDirection.ZMinus, 1.23456).Should().Be("G10 L20 P0 Z1.2346");
    }
}
