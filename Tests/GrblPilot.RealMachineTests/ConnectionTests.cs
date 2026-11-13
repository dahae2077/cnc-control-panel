/*
 * ConnectionTests.cs - part of GrblPilot real-hardware tests
 *
 * Read-only: opens the fixed link, identifies the controller and checks it is idle. No motion.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure.RealMachine;

namespace GrblPilot.RealMachineTests;

public class ConnectionTests
{
    [RealMachineFact]
    public async Task Connects_to_the_fixed_endpoint_and_identifies_the_controller()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();

        session.IsConnected.Should().BeTrue();
        session.Identity.Should().NotBeNull();
        session.Identity!.Version.Should().NotBeNullOrWhiteSpace();
        session.LastState!.State.Should().Be(ControllerStatus.Idle);

        // Every real-machine test starts from a G-code work zero taken where the machine stands.
        session.WorkZero.Should().NotBeNull("the session takes the current position as G54 zero");
        session.WorkZero!.Value.X.Should().BeApproximately(0, RealMachineSession.WorkZeroToleranceMm);
        session.WorkZero!.Value.Z.Should().BeApproximately(0, RealMachineSession.WorkZeroToleranceMm);
    }

    [RealMachineFact]
    public async Task Arms_the_motion_guard_at_the_current_position()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();

        session.Origin.Should().NotBeNull();

        var reported = await session.ReadPositionAsync();

        reported.X.Should().BeApproximately(session.Origin!.Value.X, 0.05);
        reported.Y.Should().BeApproximately(session.Origin!.Value.Y, 0.05);
        reported.Z.Should().BeApproximately(session.Origin!.Value.Z, 0.05);
    }
}
