/*
 * RealMachineEndpointTests.cs - part of GrblPilot unit tests
 *
 * The real machine's address is pinned in code; these tests fail if it is edited by accident.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;

namespace GrblPilot.UnitTests.Safety;

public class RealMachineEndpointTests
{
    [Fact]
    public void The_address_is_the_fixed_one()
    {
        RealMachineEndpoint.Host.Should().Be("192.168.0.30");
        RealMachineEndpoint.Port.Should().Be(8887);
        RealMachineEndpoint.ConnectionString.Should().Be("192.168.0.30:8887");
        RealMachineEndpoint.StreamType.Should().Be(StreamType.Tcp);
    }
}
