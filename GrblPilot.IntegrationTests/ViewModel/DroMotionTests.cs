/*
 * DroMotionTests.cs - part of GrblPilot integration tests
 *
 * DRO 좌표는 컨트롤러가 보고한 위치로 수렴해야 한다 — 보간은 그 사이를 메우는 것뿐이다.
 *
 * v0.01 / 2026-10-08 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.UI.Features.MachineStatus;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// DRO 의 숫자는 상태보고 사이를 스스로 움직인다. 컨트롤러와의 통신 주기는 건드리지 않는다 —
/// 바뀌는 것은 <b>화면을 몇 번 다시 쓰는가</b>이고, 그 값이 향하는 곳은 언제나 컨트롤러가 보고한
/// 좌표다.
/// </summary>
/// <remarks>
/// 시계를 인자로 받으므로 전부 결정적이다: 몇 밀리초 뒤에 무엇이 보이는지 계산으로 정해진다.
/// </remarks>
public sealed class DroMotionTests
{
    private const int Travel = 250;

    private static Point6D At(double x, double y = 0d, double z = 0d) => new() { X = x, Y = y, Z = z };

    /// <summary>정지·점프는 즉시 보여 준다. 사이를 메울 이동이 없기 때문이다.</summary>
    [Fact]
    public void Snap_ShowsTheReportedCoordinatesAtOnce()
    {
        var motion = new DroMotion(Travel);

        motion.MoveTo(At(0d), At(0d), 0L);      // 이미 그 자리
        motion.Snap(At(12.5d, 3d), At(20d, 3d));

        motion.Work.X.Should().Be(12.5d);
        motion.Machine.Y.Should().Be(3d);
        motion.IsMoving.Should().BeFalse("보고된 값을 그대로 보여 주는 것뿐이다");
    }

    /// <summary>보고 사이의 한가운데를 물으면 보고 사이의 값이 나온다 — 이것이 늘어난 프레임이다.</summary>
    [Fact]
    public void Advance_HalfwayThroughTheTravel_ShowsHalfway()
    {
        var motion = new DroMotion(Travel);

        motion.Snap(At(0d), At(0d));
        motion.MoveTo(At(10d), At(10d), 1_000L);

        motion.IsMoving.Should().BeTrue("보고된 위치까지 아직 갈 길이 있다");

        motion.Advance(1_000L + Travel / 2).Should().BeTrue();
        motion.Work.X.Should().BeApproximately(5d, 1e-9);
        motion.Machine.X.Should().BeApproximately(5d, 1e-9);

        motion.Advance(1_000L + Travel * 4 / 5);        // 200ms: four fifths of the way there
        motion.Work.X.Should().BeApproximately(8d, 1e-9);
    }

    /// <summary>
    /// 도착은 <b>정확히</b> 보고된 좌표다. 보간의 끝값(부동소수 오차가 남는 계산)이 아니라 보고값을
    /// 그대로 앉힌다 — DRO 는 근사값이 아니라 "지금 어디인가"를 보여 주는 계기다.
    /// </summary>
    [Fact]
    public void Advance_AtTheEndOfTheTravel_LandsExactlyOnTheReportedPosition()
    {
        var motion = new DroMotion(Travel);

        motion.Snap(At(0d), At(0d));
        motion.MoveTo(At(0.1d, -3.7d), At(0.1d, -3.7d), 0L);

        motion.Advance(Travel).Should().BeFalse("travel is over");

        motion.Work.X.Should().Be(0.1d, "보간식이 아니라 보고값 그대로");
        motion.Work.Y.Should().Be(-3.7d);
        motion.IsMoving.Should().BeFalse();
    }

    /// <summary>보고가 같은 자리면 움직일 것이 없다 — 프레임을 돌릴 이유도 없다.</summary>
    [Fact]
    public void MoveTo_TheSamePosition_HasNothingToTravel()
    {
        var motion = new DroMotion(Travel);

        motion.Snap(At(4d, 5d, 6d), At(4d, 5d, 6d));
        motion.MoveTo(At(4d, 5d, 6d), At(4d, 5d, 6d), 0L);

        motion.IsMoving.Should().BeFalse();

        motion.Advance(Travel / 2).Should().BeFalse();
        motion.Work.X.Should().Be(4d);
    }

    /// <summary>
    /// 새 보고는 <b>지금 보이는 자리에서</b> 다시 출발한다. 직전 보고의 시작점에서 다시 시작하면
    /// 그 사이에 보여 준 프레임이 사라지고 숫자가 뒤로 튄다.
    /// </summary>
    [Fact]
    public void MoveTo_WhileTravelling_RestartsFromWhereTheNumbersAre()
    {
        var motion = new DroMotion(Travel);

        motion.Snap(At(0d), At(0d));
        motion.MoveTo(At(10d), At(10d), 0L);
        motion.Advance(Travel / 2);
        motion.Work.X.Should().BeApproximately(5d, 1e-9);

        // 다음 보고가 더 멀리 있다: 출발점은 5(지금 보이는 값)이고 목표는 20 이다.
        motion.MoveTo(At(20d), At(20d), Travel / 2);
        motion.Advance(Travel / 2 + Travel / 2);        // 새 이동의 절반

        motion.Work.X.Should().BeApproximately(12.5d, 1e-9, "5 와 20 의 한가운데");
    }

    /// <summary>시계가 뒤로 가거나 앞서도 값이 보고 범위를 벗어나지 않는다.</summary>
    [Fact]
    public void Advance_BeforeTheTravelStartsOrPastTheEnd_StaysWithinTheTwoReportedPositions()
    {
        var motion = new DroMotion(Travel);

        motion.Snap(At(0d), At(0d));
        motion.MoveTo(At(8d), At(8d), 500L);

        motion.Advance(400L);                            // 시계가 조금 뒤로
        motion.Work.X.Should().Be(0d);

        motion.IsMoving.Should().BeTrue();
        motion.Advance(500L + Travel * 3);               // 한참 지난 뒤
        motion.Work.X.Should().Be(8d);
        motion.IsMoving.Should().BeFalse();
    }
}
