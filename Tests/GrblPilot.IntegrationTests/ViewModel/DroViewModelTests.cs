/*
 * DroViewModelTests.cs - part of GrblPilot integration tests
 *
 * DRO 표시: 컨트롤러가 보고한 좌표로, 보고 사이는 앱이 프레임을 만들어 움직인다.
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Protocol;
using GrblPilot.UI.Features.MachineStatus;
using GrblPilot.UI.Services;

namespace GrblPilot.IntegrationTests.ViewModel;

/// <summary>
/// 화면에 보이는 좌표의 규칙: <b>이동 중에만</b> 보고 사이를 보간하고, 그 밖의 변화(첫 보고, 기계가
/// 멈춘 뒤의 점프, 원점 설정)는 즉시 보여 준다. 값이 향하는 곳은 언제나 컨트롤러가 보고한 좌표다.
/// </summary>
public sealed class DroViewModelTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    private static DroViewModel CreateDro() => new(new ImmediateUiDispatcher());

    private static ControllerState Report(ControllerStatus state, double machineX, double workX) => new()
    {
        State = state,
        MachinePosition = new Point6D { X = machineX },
        WorkPosition = new Point6D { X = workX },
    };

    private static bool WaitFor(Func<bool> condition)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();

        while (!condition() && watch.Elapsed < Timeout)
            Thread.Sleep(10);

        return condition();
    }

    /// <summary>
    /// 첫 보고는 그대로 앉힌다. 링크가 열리자마자 기계가 어디 있는지가 화면에 있어야 한다 — 그
    /// 값으로 굴러가는 보간은 없을 뿐더러, 시작점이 없는 이동은 그릴 수도 없다.
    /// </summary>
    [Fact]
    public void TheFirstReport_ShowsTheCoordinatesAtOnce()
    {
        DroViewModel dro = CreateDro();

        dro.ApplyReport(Report(ControllerStatus.Run, 12.5d, 2.5d));

        dro.MposX.Should().Be(12.5d);
        dro.PosX.Should().Be(2.5d, "작업 좌표계도 같은 보고에서 나온다");
    }

    /// <summary>
    /// 기계가 서 있을 때의 변화는 이동이 아니다 — 원점을 잡거나(G10) 홈을 마치고 자리를 옮긴
    /// 경우다. 보간하면 기계가 움직이지 않았는데 숫자가 미끄러진다.
    /// </summary>
    [Fact]
    public void AReportWhileTheMachineIsStandingStill_ShowsTheCoordinatesAtOnce()
    {
        DroViewModel dro = CreateDro();

        dro.ApplyReport(Report(ControllerStatus.Idle, 100d, 0d));
        dro.ApplyReport(Report(ControllerStatus.Idle, 100d, 100d));    // 원점 설정: 작업 좌표만 바뀐다

        dro.MposX.Should().Be(100d);
        dro.PosX.Should().Be(100d, "기계는 서 있었고 작업 원점만 바뀌었다");
    }

    /// <summary>
    /// 이동 중에는 다음 보고가 올 때까지 숫자가 그 사이를 지나간다. 이것이 250ms 마다 튀던 화면이
    /// 프레임을 갖게 되는 이유이고, 값은 <b>보고된 좌표를 넘어서지 않는다</b> — 기계가 아직 가
    /// 있지 않은 자리를 DRO 가 먼저 보여 주면 안 된다.
    /// </summary>
    [Fact]
    public void WhileTheMachineIsMoving_TheCoordinatesTravelToTheReportedPosition()
    {
        DroViewModel dro = CreateDro();

        dro.ApplyReport(Report(ControllerStatus.Idle, 0d, 0d));
        dro.ApplyReport(Report(ControllerStatus.Run, 100d, 100d));

        dro.MposX.Should().BeLessThanOrEqualTo(100d, "보고된 좌표보다 앞서지 않는다");

        WaitFor(() => dro.MposX > 0d).Should().BeTrue(
            "보고 사이를 움직이는 프레임이 있어야 한다 (값이 0 에 멈춰 있으면 보고율 그대로다)");

        dro.MposX.Should().BeLessThanOrEqualTo(100d);

        WaitFor(() => dro.MposX == 100d).Should().BeTrue(
            "도착지는 컨트롤러가 보고한 좌표다");
        dro.PosX.Should().Be(100d, "작업 좌표도 같이 움직인다");
    }

    /// <summary>
    /// 보고가 계속 오면 매번 그 자리로 다시 겨눈다: 보여 주는 값은 마지막 보고로 계속 수렴하고,
    /// 보고가 멈추면 정확히 그 좌표에 선다. 이것이 "주기적으로 받는 실제 위치에 동기화"다.
    /// </summary>
    [Fact]
    public void EveryReport_ReaimsTheCoordinatesUntilTheyReachTheLastOne()
    {
        DroViewModel dro = CreateDro();

        dro.ApplyReport(Report(ControllerStatus.Idle, 0d, 0d));

        foreach (double x in new[] { 10d, 20d, 30d })
        {
            dro.ApplyReport(Report(ControllerStatus.Run, x, x));
            WaitFor(() => dro.MposX == x).Should().BeTrue($"보고된 {x} 에 수렴해야 한다 (지금 {dro.MposX})");
        }
    }

    /// <summary>
    /// 홈 복귀 중에도 좌표는 움직인다. 이동으로 세는 상태(Run/Jog/Home)에서만 보간하므로, 상태를
    /// 빠뜨리면 홈잉 화면만 다시 튀는 화면이 된다.
    /// </summary>
    [Theory]
    [InlineData(ControllerStatus.Run)]
    [InlineData(ControllerStatus.Jog)]
    [InlineData(ControllerStatus.Home)]
    public void EveryStateThatMovesTheMachine_IsSmoothed(ControllerStatus state)
    {
        DroViewModel dro = CreateDro();

        dro.ApplyReport(Report(ControllerStatus.Idle, 0d, 0d));
        dro.ApplyReport(Report(state, 50d, 50d));

        WaitFor(() => dro.MposX > 0d).Should().BeTrue($"{state} 는 기계를 움직이는 상태다");
        WaitFor(() => dro.MposX == 50d).Should().BeTrue();
    }

    /// <summary>
    /// 화면이 묶는 값마다 통지가 나가야 한다. 조용히 필드만 바꾸면 DRO 는 마지막으로 들은 값에 멈춰
    /// 있고, 기계가 도는데 숫자가 서 있는 화면은 멈춘 앱으로 읽힌다.
    /// </summary>
    [Fact]
    public void MovingTheCoordinates_RaisesAChangeForEveryValueTheDroBinds()
    {
        DroViewModel dro = CreateDro();
        var changed = new List<string?>();
        dro.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        dro.ApplyReport(Report(ControllerStatus.Idle, 0d, 0d));
        changed.Clear();

        dro.ApplyReport(Report(ControllerStatus.Run, 10d, 10d));
        WaitFor(() => dro.MposX == 10d).Should().BeTrue();

        changed.Should().Contain(nameof(DroViewModel.MposX))
            .And.Contain(nameof(DroViewModel.PosX));
    }

    [Fact]
    public void OptimisticZero_ShowsZeroAtOnce_AndHoldsThroughStaleReportsUntilConfirmed()
    {
        DroViewModel dro = CreateDro();
        dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 10d));

        dro.BeginOptimisticZero(GrblPilot.Core.GCode.Enums.AxisFlags.X);
        dro.PosX.Should().Be(0d);
        dro.MposX.Should().Be(10d);

        // Stale report with the same machine position: keep showing 0 while waiting.
        dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 10d));
        dro.PosX.Should().Be(0d);

        // Controller confirms zero.
        dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 0d));
        dro.PosX.Should().Be(0d);

        // Subsequent non-zero report is now mirrored directly.
        dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 5d));
        dro.PosX.Should().Be(5d);
    }

    [Fact]
    public void OptimisticZero_CancelsAndSnapsBack_WhenMachinePositionDrifts()
    {
        DroViewModel dro = CreateDro();
        dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 10d));

        dro.BeginOptimisticZero(GrblPilot.Core.GCode.Enums.AxisFlags.X);
        dro.PosX.Should().Be(0d);

        // Machine moved before confirmation: must not mask real motion.
        dro.ApplyReport(Report(ControllerStatus.Idle, 10.5d, 10.5d));
        dro.PosX.Should().Be(10.5d);
        dro.MposX.Should().Be(10.5d);
    }

    [Fact]
    public void OptimisticZero_CancelsAndSnapsBack_OnAlarmOrSettleTimeoutOrCancel()
    {
        // Alarm
        DroViewModel dro = CreateDro();
        dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 10d));
        dro.BeginOptimisticZero(GrblPilot.Core.GCode.Enums.AxisFlags.X);
        dro.ApplyReport(Report(ControllerStatus.Alarm, 10d, 10d));
        dro.PosX.Should().Be(10d);

        // Settle timeout
        dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 10d));
        dro.BeginOptimisticZero(GrblPilot.Core.GCode.Enums.AxisFlags.X);
        for (int i = 0; i < DroZeroPending.SettleReports; i++)
        {
            dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 10d));
            dro.PosX.Should().Be(0d);
        }
        dro.ApplyReport(Report(ControllerStatus.Idle, 10d, 10d));
        dro.PosX.Should().Be(10d);

        // Explicit cancel (e.g. command failure)
        dro.BeginOptimisticZero(GrblPilot.Core.GCode.Enums.AxisFlags.X);
        dro.PosX.Should().Be(0d);
        dro.CancelOptimisticZero(GrblPilot.Core.GCode.Enums.AxisFlags.X);
        dro.PosX.Should().Be(10d);
    }
}
