using Xunit;

namespace GrblPilot.Simulator.Tests;

public class GCodeInterpreterTests
{
    private readonly SimulatorConfig _config;
    private readonly VirtualMachine _machine;
    private readonly MovePlanner _planner;
    private readonly GCodeInterpreter _interpreter;

    public GCodeInterpreterTests()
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

    /// <summary>
    /// 한 줄을 실행하고, 그 줄이 만든 이동이 planner 에서 **끝날 때까지** 기다린다. 모션은
    /// 이제 백그라운드에서 진행되므로(문서 `agent/specs/grbl-protocol.md` §6.2, §6.3) 위치를 단정하려면
    /// 여기서 기다려야 한다.
    /// </summary>
    private async Task<(string response, double delay)> ExecuteAsync(string line)
    {
        var result = await _interpreter.ExecuteLineAsync(line);
        await _planner.WaitUntilIdleAsync();

        return result;
    }

    [Fact]
    public async Task EmptyLine_Returns_Ok()
    {
        var (response, delay) = await ExecuteAsync("");
        Assert.Equal("ok", response);
        Assert.Equal(0, delay);
    }

    [Fact]
    public async Task CommentLine_Returns_Ok()
    {
        var (response, delay) = await ExecuteAsync("(this is a comment)");
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task G0_Rapid_MovesCorrectly()
    {
        var (_, _) = await ExecuteAsync("G0 X10 Y5");
        Assert.Equal(10, _machine.X, 0.01);
        Assert.Equal(5, _machine.Y, 0.01);
    }

    /// <summary>
    /// G92 는 이동이 아니라 좌표 오프셋이다: 기계는 그대로 있고, 그 자리가 지정한 값으로 **읽히도록**
    /// 오프셋이 정해진다. X/Y/Z 단어를 목적지로 다루면 기계가 그 값으로 달려가는데, 실제로 그랬다 —
    /// DRO 의 0 을 누르면 축이 X0 으로 끌려가고 WPos·MPos 가 함께 0 이 되었다.
    /// </summary>
    [Fact]
    public async Task G92_SetsAnOffsetWithoutMovingTheMachine()
    {
        await ExecuteAsync("G1 X10 F1000");

        await ExecuteAsync("G92 X0");

        Assert.Equal(10, _machine.X, 0.001);      // 기계는 그대로
        Assert.Equal(0, _machine.WorkX, 0.001);   // 그 자리가 0 으로 읽힌다

        // 단어 없이 G92 만 보내면 오프셋이 지워진다 — Grbl 이 G92 를 떼는 방식이다.
        await ExecuteAsync("G92");

        Assert.Equal(10, _machine.WorkX, 0.001);
    }

    /// <summary>
    /// G10 L20 은 이동이 아니라 工件좌표계 원점 기록이다 — DRO 의 0 버튼이 보내는 줄이 이것이다.
    /// 기계는 그대로 있고, 그 자리가 DRO 에서 0 으로 읽힌다. G92 와 달리 G54 에 남으므로 G 코드가
    /// 참조하는 값 자체가 바뀐다.
    /// </summary>
    [Fact]
    public async Task G10_L20_SetsTheWorkOriginWithoutMovingTheMachine()
    {
        await ExecuteAsync("G1 X10 F1000");

        await ExecuteAsync("G10 L20 P0 X0");

        Assert.Equal(10, _machine.X, 0.001);              // 기계는 그대로
        Assert.Equal(0, _machine.WorkX, 0.001);           // 그 자리가 0 으로 읽힌다
        Assert.Equal(10, _machine.WorkOffsets[0], 0.001); // G54 X 오프셋에 기록됐다

        // P 는 좌표계를 고른다: P1 = G54, P2 = G55.
        await ExecuteAsync("G10 L20 P2 X0");

        Assert.Equal(10, _machine.WorkOffsets[3], 0.001);
    }

    /// <summary>
    /// 프로그램의 좌표는 工件좌표계다: 원점을 기계 +10 에 잡았으면 <c>G0 X0</c> 는 기계 X10 으로
    /// 가야 하고, 블록이 이름을 대지 않은 축은 그대로 있어야 한다. 워크오프셋을 무시하면 0 을 잡은
    /// 뒤의 모든 프로그램이 10mm 어긋난 곳에서 실행된다 — 헛돌리기가 소재를 파고들었다.
    /// </summary>
    [Fact]
    public async Task AG90Move_IsInTheWorkCoordinateSystem()
    {
        await ExecuteAsync("G0 X10 Y10 Z10");
        await ExecuteAsync("G10 L20 P0 X0 Y0 Z0");

        await ExecuteAsync("G90");
        await ExecuteAsync("G0 X1 Y2");   // Z 는 이름이 없으니 기계 Z 그대로다

        Assert.Equal(11, _machine.X, 0.001);
        Assert.Equal(12, _machine.Y, 0.001);
        Assert.Equal(10, _machine.Z, 0.001);
        Assert.Equal(1, _machine.WorkX, 0.001);
        Assert.Equal(2, _machine.WorkY, 0.001);
        Assert.Equal(0, _machine.WorkZ, 0.001);
    }

    [Fact]
    public async Task ARelativeMove_IsNotShiftedByTheWorkOffset()
    {
        await ExecuteAsync("G0 X10 Y10");
        await ExecuteAsync("G10 L20 P0 X0 Y0");

        await ExecuteAsync("G91");
        await ExecuteAsync("G1 X1 Y-1 F1000");

        Assert.Equal(11, _machine.X, 0.001);
        Assert.Equal(9, _machine.Y, 0.001);
    }

    [Fact]
    public async Task G1_Linear_MovesCorrectly()
    {
        var (response, _) = await ExecuteAsync("G1 X5 Y0 F5000");
        Assert.Equal("ok", response);
        Assert.Equal(5, _machine.X, 0.01);
        Assert.Equal(0, _machine.Y, 0.01);
        Assert.Equal(5000, _machine.FeedRate, 0.01);
    }

    [Fact]
    public async Task G90_AbsoluteMode_UsesAbsoluteCoords()
    {
        // First move to 5,5
        await ExecuteAsync("G0 X5 Y5");
        // G90 by default, so with G90 X10 should go to X=10
        await ExecuteAsync("G90");
        var (_, _) = await ExecuteAsync("G1 X10 F5000");
        Assert.Equal(10, _machine.X, 0.01);
    }

    [Fact]
    public async Task G91_RelativeMode_UsesIncrementalCoords()
    {
        await ExecuteAsync("G0 X5 Y5");
        await ExecuteAsync("G91");
        var (_, _) = await ExecuteAsync("G1 X3 Y-2 F5000");
        Assert.Equal(8, _machine.X, 0.01);  // 5 + 3
        Assert.Equal(3, _machine.Y, 0.01);  // 5 + (-2)
    }

    [Fact]
    public async Task G4_Dwell_Returns_Ok()
    {
        var (response, delay) = await ExecuteAsync("G4 P0.1");
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task G54_to_G59_SwitchCoordSystem()
    {
        // Set G55 offset
        _machine.WorkOffsets[(2 - 1) * 3] = 10;     // G55 X offset = 10
        _machine.WorkOffsets[(2 - 1) * 3 + 1] = 20;  // G55 Y offset = 20

        await ExecuteAsync("G55");
        Assert.Equal(2, _machine.ActiveCoordSystem);
    }

    [Fact]
    public async Task M3_SpindleCW_SetsState()
    {
        var (response, _) = await ExecuteAsync("M3 S5000");
        Assert.Equal("ok", response);
        Assert.True(_machine.SpindleCW);
        Assert.False(_machine.SpindleCCW);
        Assert.Equal(5000, _machine.SpindleRPM);
    }

    [Fact]
    public async Task M5_SpindleStop_ClearsState()
    {
        _machine.SetSpindleState(cw: true, ccw: false);
        var (response, _) = await ExecuteAsync("M5");
        Assert.Equal("ok", response);
        Assert.False(_machine.SpindleCW);
        Assert.False(_machine.SpindleCCW);
    }

    [Fact]
    public async Task M7_M8_Coolant_SetsState()
    {
        var (_, _) = await ExecuteAsync("M7");
        Assert.True(_machine.MistCoolant);
        Assert.False(_machine.FloodCoolant);

        var (_, _) = await ExecuteAsync("M8");
        Assert.True(_machine.MistCoolant);
        Assert.True(_machine.FloodCoolant);
    }

    [Fact]
    public async Task M9_CoolantOff_ClearsState()
    {
        _machine.MistCoolant = true;
        _machine.FloodCoolant = true;
        var (_, _) = await ExecuteAsync("M9");
        Assert.False(_machine.MistCoolant);
        Assert.False(_machine.FloodCoolant);
    }

    [Fact]
    public async Task G20_Inches_ConvertsToMm()
    {
        await ExecuteAsync("G20");
        Assert.False(_machine.IsMetric);

        var (_, _) = await ExecuteAsync("G1 X0.5 F5000");
        // 0.5 inches = 12.7 mm
        Assert.True(Math.Abs(_machine.X - 12.7) < 1.0,
            $"Expected X ~12.7, got {_machine.X}");
    }

    [Fact]
    public async Task G21_Millimeter_KeepsMm()
    {
        await ExecuteAsync("G21");
        Assert.True(_machine.IsMetric);

        var (_, _) = await ExecuteAsync("G1 X5 F5000");
        Assert.Equal(5, _machine.X, 0.01);
    }

    [Fact]
    public async Task G17_XY_Plane_SetsPlane()
    {
        var (_, _) = await ExecuteAsync("G17");
        Assert.Equal(17, _machine.Plane);
    }

    [Fact]
    public async Task G18_XZ_Plane_SetsPlane()
    {
        var (_, _) = await ExecuteAsync("G18");
        Assert.Equal(18, _machine.Plane);
    }

    [Fact]
    public async Task G19_YZ_Plane_SetsPlane()
    {
        var (_, _) = await ExecuteAsync("G19");
        Assert.Equal(19, _machine.Plane);
    }

    [Fact]
    public async Task G28_GoHome_MovesToOrigin()
    {
        await ExecuteAsync("G0 X10 Y5 Z2");
        var (_, _) = await ExecuteAsync("G28");
        Assert.Equal(0, _machine.X, 0.01);
        Assert.Equal(0, _machine.Y, 0.01);
        Assert.Equal(0, _machine.Z, 0.01);
    }

    [Fact]
    public async Task T_ToolChange_SetsToolIndex()
    {
        var (_, _) = await ExecuteAsync("T5");
        Assert.Equal(5, _machine.ToolIndex);
    }

    [Fact]
    public async Task MultipleCommands_OneLine_ProcessesAll()
    {
        var (response, _) = await ExecuteAsync("G90 G21 G17");
        Assert.Equal("ok", response);
        Assert.True(_machine.IsAbsoluteMode);
        Assert.True(_machine.IsMetric);
        Assert.Equal(17, _machine.Plane);
    }

    [Fact]
    public async Task SemicolonComment_Ignored()
    {
        var (response, _) = await ExecuteAsync("G1 X5 F5000 ; move to X5");
        Assert.Equal("ok", response);
        Assert.Equal(5, _machine.X, 0.01);
    }

    [Fact]
    public async Task WhiteSpace_Trimmed()
    {
        var (response, _) = await ExecuteAsync("  G1 X5 Y5 F5000  ");
        Assert.Equal("ok", response);
        Assert.Equal(5, _machine.X, 0.01);
        Assert.Equal(5, _machine.Y, 0.01);
    }
}
