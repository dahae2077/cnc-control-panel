/*
 * MotionSafetyGuardTests.cs - part of GrblPilot unit tests
 *
 * The guard is the last line of defence for a physical machine, so its refusals are pinned here:
 * wrong axis, too far in one move, too far from the origin, unknown position, raw motion lines.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Protocol;
using GrblPilot.Core.Safety;

namespace GrblPilot.UnitTests.Safety;

public class MotionSafetyGuardTests
{
    private static readonly Point6D Origin = new() { X = 100, Y = -50, Z = 12.5 };

    /// <summary>Armed with the work zero taken — the state a motion test must reach before a jog.</summary>
    private static MotionSafetyGuard Armed()
    {
        var guard = new MotionSafetyGuard();
        guard.Arm(Origin);
        guard.MarkWorkZero(new Point6D());
        return guard;
    }

    [Fact]
    public void Arm_captures_the_origin_and_reports_armed()
    {
        var guard = new MotionSafetyGuard();
        guard.Arm(Origin);

        guard.IsArmed.Should().BeTrue();
        guard.Origin.Should().Be(Origin);
        guard.LastPosition.Should().Be(Origin);
        guard.MaxTravelMm.Should().Be(5.0);
        guard.IsWorkZeroSet.Should().BeFalse("arming captures the envelope; the work zero is a separate step");
    }

    [Fact]
    public void Disarm_stops_guarding()
    {
        var guard = Armed();

        guard.Disarm();

        guard.IsArmed.Should().BeFalse();
        guard.Origin.Should().BeNull();
        guard.IsWorkZeroSet.Should().BeFalse();
    }

    /// <summary>
    /// The one refusal no test may bypass: a jog before the work zero is taken. Without it the
    /// first program line is measured from whatever offset the last job left in G54.
    /// </summary>
    [Fact]
    public void Jog_before_the_work_zero_is_refused()
    {
        var guard = new MotionSafetyGuard();
        guard.Arm(Origin);

        guard.Invoking(g => g.EnsureAllowed(new JogCommand('X', 1, 300)))
             .Should().Throw<MotionSafetyException>().WithMessage("*work zero*");
    }

    [Fact]
    public void Jog_without_arming_is_refused()
    {
        var guard = new MotionSafetyGuard();

        Action act = () => guard.EnsureAllowed(new JogCommand('X', 1, 300));

        act.Should().Throw<MotionSafetyException>().WithMessage("*not armed*");
    }

    [Theory]
    [InlineData('X', 5.0)]
    [InlineData('X', -5.0)]
    [InlineData('Y', 5.0)]
    [InlineData('Z', -5.0)]
    [InlineData('X', 0.001)]
    public void Jog_inside_the_envelope_is_allowed(char axis, double distance)
    {
        var guard = Armed();

        guard.Invoking(g => g.EnsureAllowed(new JogCommand(axis, distance, 300)))
             .Should().NotThrow();
    }

    [Theory]
    [InlineData('A', 1.0)]
    [InlineData('B', 1.0)]
    [InlineData('C', 1.0)]
    public void Other_axes_are_refused(char axis, double distance)
    {
        var guard = Armed();

        guard.Invoking(g => g.EnsureAllowed(new JogCommand(axis, distance, 300)))
             .Should().Throw<MotionSafetyException>().WithMessage("*X/Y/Z*");
    }

    [Theory]
    [InlineData(5.001)]
    [InlineData(-5.001)]
    [InlineData(50)]
    public void A_single_jog_longer_than_five_millimetres_is_refused(double distance)
    {
        var guard = Armed();

        guard.Invoking(g => g.EnsureAllowed(new JogCommand('X', distance, 300)))
             .Should().Throw<MotionSafetyException>().WithMessage("*5.0 mm*");
    }

    [Fact]
    public void A_non_finite_distance_is_refused()
    {
        var guard = Armed();

        guard.Invoking(g => g.EnsureAllowed(new JogCommand('X', double.NaN, 300)))
             .Should().Throw<MotionSafetyException>();
    }

    [Fact]
    public void Two_jogs_that_together_leave_the_envelope_are_refused()
    {
        var guard = Armed();

        guard.EnsureAllowed(new JogCommand('X', 3, 300));
        guard.RecordPosition(new Point6D { X = 103, Y = -50, Z = 12.5 });

        guard.Invoking(g => g.EnsureAllowed(new JogCommand('X', 3, 300)))
             .Should().Throw<MotionSafetyException>().WithMessage("*outside*");
    }

    [Fact]
    public void A_reported_position_outside_the_envelope_is_refused()
    {
        var guard = Armed();

        guard.Invoking(g => g.RecordPosition(new Point6D { X = 100, Y = 56, Z = 12.5 }))
             .Should().Throw<MotionSafetyException>().WithMessage("*envelope*");
    }

    [Fact]
    public void A_non_finite_reported_position_is_refused()
    {
        var guard = Armed();

        guard.Invoking(g => g.RecordPosition(new Point6D { X = double.PositiveInfinity }))
             .Should().Throw<MotionSafetyException>();
    }

    [Theory]
    [InlineData("G0 X10")]
    [InlineData("g1 x10 y10")]
    [InlineData("G2 I1 J1")]
    [InlineData("G28")]
    [InlineData("G53 G0 Z0")]
    [InlineData("G91 G1 X1")]
    [InlineData("G10 L2 P1 X0 Y0 Z0")]
    [InlineData("G10 L20 P0 X5")]
    [InlineData("G10 L20 P0 X0 Y0 Z0 A0")]
    [InlineData("$J=G91 X1 F300")]
    [InlineData("$H")]
    public void Raw_motion_lines_are_refused_while_armed(string line)
    {
        var guard = Armed();

        guard.Invoking(g => g.EnsureSentLineAllowed(line))
             .Should().Throw<MotionSafetyException>();
    }

    [Theory]
    [InlineData("?")]
    [InlineData("$I+")]
    [InlineData("$$")]
    [InlineData("M5")]
    [InlineData("S1000")]
    [InlineData("G54")]
    [InlineData("G10 L20 P0 X0 Y0 Z0")]
    public void Non_motion_lines_are_allowed_while_armed(string line)
    {
        var guard = Armed();

        guard.Invoking(g => g.EnsureSentLineAllowed(line)).Should().NotThrow();
    }

    [Fact]
    public void A_disarmed_guard_does_not_inspect_lines()
    {
        var guard = new MotionSafetyGuard();

        guard.Invoking(g => g.EnsureSentLineAllowed("G0 X100")).Should().NotThrow();
        guard.Invoking(g => g.RecordPosition(new Point6D { X = 1e6 })).Should().NotThrow();
    }
}
