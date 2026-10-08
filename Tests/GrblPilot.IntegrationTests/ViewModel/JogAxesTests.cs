/*
 * JogAxesTests.cs - part of GrblPilot integration tests
 *
 * Which rotary axes the panels build rows for: the controller names them in the handshake, and a
 * machine without an axis must not show — or reserve — anything for it.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Features.Jog;
using GrblPilot.UI.Features.MachineStatus;
using NSubstitute;
using Xunit;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// The list of axes belongs to the machine, not to a panel: <see cref="StatusViewModel"/> reads it
/// out of the handshake, and both the DRO and the jog panel build their A/B/C rows from it. A row
/// for an axis the machine does not have is Collapsed, so it takes no room at all.
/// </summary>
public sealed class JogAxesTests
{
    /// <summary>A status ViewModel whose controller has not answered yet, plus a jog panel on it.</summary>
    private static (StatusViewModel Status, JogViewModel Jog) CreatePanel()
    {
        StatusViewModel status = new(
            Substitute.For<IControllerProtocol>(), Substitute.For<Core.Machine.IMachineState>(),
            new OverrideViewModel(Substitute.For<IControllerProtocol>()),
            Substitute.For<ICommunicationService>());

        return (status, new JogViewModel(Substitute.For<IControllerProtocol>(), status));
    }

    [Fact]
    public void BeforeTheControllerAnswers_NoRotaryAxisIsLaidOut()
    {
        (StatusViewModel status, JogViewModel jog) = CreatePanel();

        status.ReportedAxes.Should().BeEmpty();

        // Nothing is reserved: an unanswered handshake has no axes to show.
        status.HasAxisA.Should().BeFalse();
        status.HasAxisB.Should().BeFalse();
        status.HasAxisC.Should().BeFalse();

        jog.AxisAVisible.Should().BeFalse();
        jog.AxisBVisible.Should().BeFalse();
        jog.AxisCVisible.Should().BeFalse();
    }

    [Fact]
    public void AThreeAxisMachine_HasNoRotaryAxis()
    {
        (StatusViewModel status, JogViewModel jog) = CreatePanel();
        status.ReportedAxes = "XYZ";

        status.HasAxisA.Should().BeFalse("a three-axis machine has no rotary axis to show");
        jog.AxisAVisible.Should().BeFalse();
        jog.AxisBVisible.Should().BeFalse();
        jog.AxisCVisible.Should().BeFalse();
    }

    [Fact]
    public void AFourAxisMachine_ShowsAOnly()
    {
        (StatusViewModel status, JogViewModel jog) = CreatePanel();
        status.ReportedAxes = "XYZA";

        status.HasAxisA.Should().BeTrue();
        jog.AxisAVisible.Should().BeTrue();
        jog.AxisBVisible.Should().BeFalse();
        jog.AxisCVisible.Should().BeFalse();
    }

    [Fact]
    public void ASixAxisMachine_ShowsAllThree()
    {
        (StatusViewModel status, JogViewModel jog) = CreatePanel();
        status.ReportedAxes = "XYZABC";

        status.HasAxisA.Should().BeTrue();
        status.HasAxisB.Should().BeTrue();
        status.HasAxisC.Should().BeTrue();

        jog.AxisAVisible.Should().BeTrue();
        jog.AxisBVisible.Should().BeTrue();
        jog.AxisCVisible.Should().BeTrue();
    }

    /// <summary>
    /// Letters are what decides, not the count: a controller reporting six axes as XYZUVW has no A,
    /// and reading the count alone would put a dead row on both panels.
    /// </summary>
    [Fact]
    public void ARotaryAxisTheControllerDoesNotName_StaysOut()
    {
        (StatusViewModel status, JogViewModel jog) = CreatePanel();
        status.ReportedAxes = "XYZUVW";

        status.HasAxisA.Should().BeFalse();
        jog.AxisAVisible.Should().BeFalse();
        jog.AxisBVisible.Should().BeFalse();
        jog.AxisCVisible.Should().BeFalse();
    }
}
