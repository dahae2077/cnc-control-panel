/*
 * MotionTests.cs - part of GrblPilot real-hardware tests
 *
 * The only tests allowed to move the real machine. Every move goes through the guarded session:
 * X/Y/Z only, 1 mm at a time, and back to the origin before the next axis. The guard is verified
 * first (a 6 mm jog must never be sent), because a test that cannot refuse is not a safety net.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Safety;
using GrblPilot.Infrastructure.RealMachine;

namespace GrblPilot.RealMachineTests;

public class MotionTests
{
    private const double StepMm = 1.0;

    [RealMachineFact]
    public async Task Guard_refuses_more_than_five_millimetres_without_moving()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();

        Func<Task> act = () => session.JogAsync('X', 6.0);

        await act.Should().ThrowAsync<MotionSafetyException>();
        await session.VerifyAtOriginAsync();
    }

    [RealMachineFact]
    public async Task Each_axis_moves_one_millimetre_and_returns_to_origin()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();

        foreach (char axis in "XYZ")
        {
            Point6D before = await session.ReadPositionAsync();

            await session.JogAsync(axis, StepMm);

            Point6D moved = await session.ReadPositionAsync();
            Delta(moved, before, axis).Should().BeApproximately(StepMm, 0.2,
                "the machine should have moved 1 mm on {0}", axis);
            Distance(moved, session.Origin!.Value).Should().BeLessThanOrEqualTo(MotionSafetyGuard.EnvelopeMm);

            await session.ReturnToOriginAsync();
        }
    }

    [RealMachineFact]
    public async Task Two_three_millimetre_jogs_cannot_leave_the_envelope()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();

        await session.JogAsync('X', 3.0);

        Func<Task> second = () => session.JogAsync('X', 3.0);

        // 3 + 3 mm would be 6 mm from the origin: refused before anything is sent.
        await second.Should().ThrowAsync<MotionSafetyException>();

        await session.ReturnToOriginAsync();
    }

    private static double Delta(Point6D position, Point6D reference, char axis) =>
        axis switch
        {
            'X' => position.X - reference.X,
            'Y' => position.Y - reference.Y,
            _ => position.Z - reference.Z,
        };

    private static double Distance(Point6D a, Point6D b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)));
}
