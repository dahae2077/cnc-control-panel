using System.Diagnostics;
using Xunit;

namespace GrblPilot.Simulator.Tests;

/// <summary>
/// planner 의 시간 계약. 두 가지를 고정한다:
/// <list type="number">
/// <item>이동은 **명목 시간**(거리 ÷ 이송속도)만큼 걸린다 — 진행률을 틱 수로 세면
/// `Task.Delay(10)` 의 실제 틱(~15.6ms) 때문에 이동이 그보다 느려진다.</item>
/// <item>planner 버퍼가 1이면 다음 줄은 **앞선 이동이 끝난 뒤**에 수용된다 —
/// 수동 테스트에서 앱의 진행이 축 이송과 함께 가게 하는 옵션의 근거다.</item>
/// </list>
/// </summary>
public class MovePlannerTests
{
    /// <summary>10mm ÷ F600 = 1.0초. 관찰 창을 만들 만큼 길고 테스트는 빠르다.</summary>
    private const double NominalMilliseconds = 1000d;

    /// <summary>두 줄을 연달아 넣고, **둘째 줄이 수용되기까지** 걸린 시간을 잰다.</summary>
    private static async Task<double> TimeToSecondAcceptAsync(int planBufferSize)
    {
        var config = new SimulatorConfig { PlanBufferSize = planBufferSize };
        var machine = new VirtualMachine(config);
        using var planner = new MovePlanner(machine, config);

        var watch = Stopwatch.StartNew();
        await planner.AcceptAsync(10d, 0d, 0d, 600d, isRapid: false);
        await planner.AcceptAsync(20d, 0d, 0d, 600d, isRapid: false);
        double elapsed = watch.Elapsed.TotalMilliseconds;

        await planner.WaitUntilIdleAsync(TimeSpan.FromSeconds(5));
        return elapsed;
    }

    [Fact]
    public async Task MoveTakesTheNominalTime()
    {
        var config = new SimulatorConfig();
        var machine = new VirtualMachine(config);
        using var planner = new MovePlanner(machine, config);

        var watch = Stopwatch.StartNew();
        await planner.AcceptAsync(10d, 0d, 0d, 600d, isRapid: false);
        await planner.WaitUntilIdleAsync(TimeSpan.FromSeconds(5));
        watch.Stop();

        double elapsed = watch.Elapsed.TotalMilliseconds;

        Assert.True(elapsed >= NominalMilliseconds * 0.9d,
            $"10mm at F600 이동은 명목 시간만큼 걸린다 (실제 {elapsed:F0}ms, 명목 {NominalMilliseconds:F0}ms)");
        Assert.True(elapsed < NominalMilliseconds * 1.3d,
            $"이동 시간이 명목에서 벗어난다 (실제 {elapsed:F0}ms, 명목 {NominalMilliseconds:F0}ms)");
    }

    [Fact]
    public async Task OneBlockPlanner_HoldsTheNextLineUntilTheMoveFinished()
    {
        double elapsed = await TimeToSecondAcceptAsync(planBufferSize: 1);

        Assert.True(elapsed >= NominalMilliseconds * 0.7d,
            $"버퍼가 1이면 둘째 줄은 앞선 이동이 끝난 뒤에 수용된다 (실제 {elapsed:F0}ms)");
    }

    [Fact]
    public async Task DefaultPlanner_AcceptsTheNextLineRightAway()
    {
        double elapsed = await TimeToSecondAcceptAsync(planBufferSize: 15);

        Assert.True(elapsed < 300d,
            $"기본 planner 는 버퍼 깊이만큼 앞서 수용한다 (실제 {elapsed:F0}ms)");
    }
}
