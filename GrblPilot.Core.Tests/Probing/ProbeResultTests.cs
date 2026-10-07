using GrblPilot.Core.Probing;

namespace GrblPilot.Core.Tests.Probing;

/// <summary>
/// What the controller's answer means. The two failures are kept apart on purpose, because the operator
/// fixes them differently: one says "the tool is already touching something", the other "it never got
/// there".
/// </summary>
public class ProbeResultTests
{
    [Fact]
    public void AProbeReport_IsAProbedPoint()
    {
        ProbeResult result = ProbeResult.FromReport("[PRB:1.000,-2.500,3.000:1]");

        result.Success.Should().BeTrue();
        result.Outcome.Should().Be(ProbeOutcome.Contact);
        result.Position.X.Should().Be(1d);
        result.Position.Y.Should().Be(-2.5d);
        result.Position.Z.Should().Be(3d);
    }

    [Fact]
    public void AReportThatFoundNothing_IsNotASuccess()
    {
        // G38.3/G38.5 answer this way instead of alarming; the position is where the move ran out.
        ProbeResult result = ProbeResult.FromReport("[PRB:0.000,0.000,-10.000:0]");

        result.Success.Should().BeFalse();
        result.Outcome.Should().Be(ProbeOutcome.NoContact);
        result.Position.Z.Should().Be(-10d);
    }

    [Fact]
    public void AnUnreadableReport_IsAbortedRatherThanReadAsContact() =>
        ProbeResult.FromReport("nonsense").Outcome.Should().Be(ProbeOutcome.Aborted);

    [Fact]
    public void TheProbeAlarms_AreToldApart()
    {
        ProbeResult.FromAlarmCode(4).Outcome.Should().Be(ProbeOutcome.AlreadyTripped);
        ProbeResult.FromAlarmCode(5).Outcome.Should().Be(ProbeOutcome.NoContact);

        // Any other alarm is not this probe's doing (a hard limit, say) — it ends the wait without
        // claiming the probe touched something.
        ProbeResult.FromAlarmCode(1).Outcome.Should().Be(ProbeOutcome.Aborted);
    }

    [Fact]
    public void ARefusedLine_KeepsTheControllerErrorCode()
    {
        ProbeResult result = ProbeResult.Rejected(9);

        result.Outcome.Should().Be(ProbeOutcome.Rejected);
        result.Success.Should().BeFalse();
        result.Detail.Should().Be("error:9");
    }
}
