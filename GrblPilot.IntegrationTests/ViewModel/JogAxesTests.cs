/*
 * JogAxesTests.cs - part of GrblPilot integration tests
 *
 * The jog panel's rotary axes: which of A/B/C the controller's handshake says it has, and what the
 * panel does with the ones it does not.
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Grbl;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Jog;
using NSubstitute;
using Xunit;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The A/B/C jog pairs are laid out on every machine and switched with Visibility: an axis the
/// controller does not have is hidden (never collapsed, so the panel keeps its shape), and one
/// nobody has reported yet is disabled rather than hidden.
/// </summary>
public sealed class JogAxesTests
{
    /// <summary>A jog ViewModel whose controller has not answered yet.</summary>
    private static JogViewModel CreateJog() =>
        new(Substitute.For<IGrblProtocol>(), Substitute.For<ICommunicationService>());

    [Fact]
    public void BeforeTheControllerAnswers_EveryRotaryAxisIsLaidOutButDisabled()
    {
        JogViewModel jog = CreateJog();

        jog.AxesKnown.Should().BeFalse();
        jog.ReportedAxes.Should().BeEmpty();

        // Laid out: the operator sees where the axes will be, and the panel does not resize later.
        jog.AxisAVisible.Should().BeTrue();
        jog.AxisBVisible.Should().BeTrue();
        jog.AxisCVisible.Should().BeTrue();

        // Disabled: a machine nobody has asked yet must not offer a jog it may not have.
        jog.AxisAEnabled.Should().BeFalse();
        jog.AxisBEnabled.Should().BeFalse();
        jog.AxisCEnabled.Should().BeFalse();
    }

    [Fact]
    public void AThreeAxisMachine_HidesAndDisablesEveryRotaryAxis()
    {
        JogViewModel jog = CreateJog();
        jog.ReportedAxes = "XYZ";

        jog.AxesKnown.Should().BeTrue();

        foreach (bool visible in new[] { jog.AxisAVisible, jog.AxisBVisible, jog.AxisCVisible })
            visible.Should().BeFalse("a three-axis machine has no rotary axis to jog");
    }

    [Fact]
    public void AFourAxisMachine_OffersAOnly()
    {
        JogViewModel jog = CreateJog();
        jog.ReportedAxes = "XYZA";

        jog.AxisAVisible.Should().BeTrue();
        jog.AxisAEnabled.Should().BeTrue();
        jog.AxisBVisible.Should().BeFalse();
        jog.AxisCVisible.Should().BeFalse();
    }

    [Fact]
    public void ASixAxisMachine_OffersAllThree()
    {
        JogViewModel jog = CreateJog();
        jog.ReportedAxes = "XYZABC";

        foreach (bool enabled in new[] { jog.AxisAEnabled, jog.AxisBEnabled, jog.AxisCEnabled })
            enabled.Should().BeTrue();
    }

    /// <summary>
    /// Letters are what decides, not the count: a controller reporting six axes as XYZUVW has no A
    /// to jog, and reading the count alone would put three dead buttons on the panel.
    /// </summary>
    [Fact]
    public void ARotaryAxisTheControllerDoesNotName_StaysHidden()
    {
        JogViewModel jog = CreateJog();
        jog.ReportedAxes = "XYZUVW";

        jog.AxisAVisible.Should().BeFalse();
        jog.AxisBVisible.Should().BeFalse();
        jog.AxisCVisible.Should().BeFalse();
    }
}
