/*
 * GrblConstantsTests.cs - part of ioSender Core test library
 *
 * v0.01 / 2026-06-19
 */

using GrblPilot.Core.Grbl;

namespace GrblPilot.Core.Tests.Grbl;

public class GrblConstantsTests
{
    [Fact]
    public void CMD_RESET_Is0x18()
    {
        GrblConstants.CMD_RESET.Should().Be(0x18);
    }

    [Fact]
    public void CMD_CYCLE_START_Is0x81()
    {
        GrblConstants.CMD_CYCLE_START.Should().Be(0x81);
    }

    [Fact]
    public void CMD_UNLOCK_IsDollarX()
    {
        GrblConstants.CMD_UNLOCK.Should().Be("$X");
    }

    [Fact]
    public void AxisConstants_XAxis0()
    {
        GrblConstants.X_AXIS.Should().Be(0);
    }
}
