using Xunit;

namespace GrblPilot.Simulator.Tests;

/// <summary>
/// The controller's own side of the tool table: what a <c>G10 L1</c> leaves behind and what a
/// program's <c>G43</c> applies out of it (<c>agent/specs/grblhal-protocol.md</c> §7.6).
/// </summary>
/// <remarks>
/// The table is the controller's storage, not the app's file: that is why a reset leaves it alone and
/// why the applied offset — which is run state — goes away with the reset.
/// </remarks>
public class ToolTableTests
{
    private readonly SimulatorConfig _config;
    private readonly VirtualMachine _machine;
    private readonly MovePlanner _planner;
    private readonly GCodeInterpreter _interpreter;

    public ToolTableTests()
    {
        _config = new SimulatorConfig
        {
            MaxTravelX = 300, MaxTravelY = 200, MaxTravelZ = 100,
            MaxFeedRate = 2000, RapidFeedRate = 5000,
            Axes = 3
        };
        _machine = new VirtualMachine(_config);
        _planner = new MovePlanner(_machine, _config);
        _interpreter = new GCodeInterpreter(_machine, _planner);
    }

    /// <summary>Runs one line and waits for whatever motion it started to finish.</summary>
    private async Task ExecuteAsync(string line)
    {
        await _interpreter.ExecuteLineAsync(line);
        await _planner.WaitUntilIdleAsync();
    }

    [Fact]
    public async Task G10L1_KeepsTheLengthUnderTheToolNumber()
    {
        await ExecuteAsync("G10 L1 P7 Z-12.5");

        Assert.Equal(-12.5, _machine.ToolLengths[7], 0.001);
    }

    [Fact]
    public async Task G10L1_DoesNotMoveTheTool()
    {
        // 표를 쓰는 줄은 이동이 아니다 — Z 워드가 있어도 축이 그리로 가지 않는다.
        _machine.MoveTo(10, 20, 30);

        await ExecuteAsync("G10 L1 P1 Z-12.5");

        Assert.Equal(10, _machine.X, 0.001);
        Assert.Equal(20, _machine.Y, 0.001);
        Assert.Equal(30, _machine.Z, 0.001);
    }

    [Fact]
    public async Task G10L1_ForNoTool_KeepsNothing()
    {
        await ExecuteAsync("G10 L1 P0 Z-12.5");

        Assert.Empty(_machine.ToolLengths);
    }

    [Fact]
    public async Task G43_AppliesTheLengthTheTableHolds()
    {
        await ExecuteAsync("G10 L1 P7 Z-12.5");
        _machine.MoveTo(0, 0, 40);

        await ExecuteAsync("G43 H7");

        Assert.Equal(-12.5, _machine.ToolLengthOffset, 0.001);
        Assert.Equal(52.5, _machine.WorkZ, 0.001); // 40 - (-12.5): the tool stays, the reading shifts
    }

    [Fact]
    public async Task G43_ForAToolTheTableDoesNotHold_AppliesNothing()
    {
        await ExecuteAsync("G43 H7");

        Assert.Equal(0, _machine.ToolLengthOffset, 0.001);
    }

    [Fact]
    public async Task G43WithAZWord_CarriesTheOffsetItself()
    {
        // G43.1 형태: H 워드가 없으면 블록의 Z 워드가 곧 오프셋이다.
        await ExecuteAsync("G43.1 Z-3.5");

        Assert.Equal(-3.5, _machine.ToolLengthOffset, 0.001);
    }

    [Fact]
    public async Task G49_TakesTheOffsetOffWithoutMoving()
    {
        await ExecuteAsync("G10 L1 P7 Z-12.5");
        await ExecuteAsync("G43 H7");
        _machine.MoveTo(0, 0, 40);

        await ExecuteAsync("G49");

        Assert.Equal(0, _machine.ToolLengthOffset, 0.001);
        Assert.Equal(40, _machine.Z, 0.001);
        Assert.Equal(40, _machine.WorkZ, 0.001);
    }

    [Fact]
    public async Task AResetTakesTheAppliedOffsetOffButKeepsTheTable()
    {
        // 적용된 오프셋은 실행 상태, 표는 컨트롤러의 저장소다 — 실제 컨트롤러와 같다.
        await ExecuteAsync("G10 L1 P7 Z-12.5");
        await ExecuteAsync("G43 H7");

        _machine.Reset();

        Assert.Equal(0, _machine.ToolLengthOffset, 0.001);
        Assert.Equal(-12.5, _machine.ToolLengths[7], 0.001);
    }

    [Fact]
    public async Task TheStatusReport_CarriesTheAppliedToolLengthInItsWorkOffsets()
    {
        // 앱은 상태보고의 WCO에서 작업 좌표를 되돌려 계산한다 — G43이 보고에 실려야 DRO가 움직인다.
        await ExecuteAsync("G10 L1 P7 Z-12.5");
        await ExecuteAsync("G43 H7");

        var builder = new ResponseBuilder(_machine, _config);

        Assert.Contains("|WCO:0.000,0.000,-12.500", builder.BuildStatusReport());
    }

    [Fact]
    public async Task TheNgcParameters_CarryTheToolTableTheControllerKeeps()
    {
        // 앱이 컨트롤러 표를 읽어 올 수 있어야 한다 — 쓰기(G10 L1)만 있고 읽기가 없으면 기계가
        // 들고 있는 것과 화면이 영영 다르다.
        await ExecuteAsync("G10 L1 P7 Z-12.5");
        await ExecuteAsync("G10 L1 P3 Z4.0");

        var builder = new ResponseBuilder(_machine, _config);
        string[] response = builder.GetNgcParameters();

        Assert.Contains("[TLB:3:0.000,0.000,4.000:0.000:]", response);
        Assert.Contains("[TLB:7:0.000,0.000,-12.500:0.000:]", response);
    }

    [Fact]
    public void AnEmptyToolTable_ReportsNoTlbLines()
    {
        var builder = new ResponseBuilder(_machine, _config);

        Assert.DoesNotContain(builder.GetNgcParameters(), line => line.StartsWith("[TLB:"));
    }
}
