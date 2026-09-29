using Xunit;

namespace GrblSimulator.Tests;

public class GCodeInterpreterTests
{
    private readonly SimulatorConfig _config;
    private readonly VirtualMachine _machine;
    private readonly MotionEngine _motion;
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
        _motion = new MotionEngine(_machine, _config);
        _interpreter = new GCodeInterpreter(_machine, _motion);
    }

    [Fact]
    public async Task EmptyLine_Returns_Ok()
    {
        var (response, delay) = await _interpreter.ExecuteLineAsync("");
        Assert.Equal("ok", response);
        Assert.Equal(0, delay);
    }

    [Fact]
    public async Task CommentLine_Returns_Ok()
    {
        var (response, delay) = await _interpreter.ExecuteLineAsync("(this is a comment)");
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task G0_Rapid_MovesCorrectly()
    {
        var (_, _) = await _interpreter.ExecuteLineAsync("G0 X10 Y5");
        Assert.Equal(10, _machine.X, 0.01);
        Assert.Equal(5, _machine.Y, 0.01);
    }

    [Fact]
    public async Task G1_Linear_MovesCorrectly()
    {
        var (response, _) = await _interpreter.ExecuteLineAsync("G1 X5 Y0 F5000");
        Assert.Equal("ok", response);
        Assert.Equal(5, _machine.X, 0.01);
        Assert.Equal(0, _machine.Y, 0.01);
        Assert.Equal(5000, _machine.FeedRate, 0.01);
    }

    [Fact]
    public async Task G90_AbsoluteMode_UsesAbsoluteCoords()
    {
        // First move to 5,5
        await _interpreter.ExecuteLineAsync("G0 X5 Y5");
        // G90 by default, so with G90 X10 should go to X=10
        await _interpreter.ExecuteLineAsync("G90");
        var (_, _) = await _interpreter.ExecuteLineAsync("G1 X10 F5000");
        Assert.Equal(10, _machine.X, 0.01);
    }

    [Fact]
    public async Task G91_RelativeMode_UsesIncrementalCoords()
    {
        await _interpreter.ExecuteLineAsync("G0 X5 Y5");
        await _interpreter.ExecuteLineAsync("G91");
        var (_, _) = await _interpreter.ExecuteLineAsync("G1 X3 Y-2 F5000");
        Assert.Equal(8, _machine.X, 0.01);  // 5 + 3
        Assert.Equal(3, _machine.Y, 0.01);  // 5 + (-2)
    }

    [Fact]
    public async Task G4_Dwell_Returns_Ok()
    {
        var (response, delay) = await _interpreter.ExecuteLineAsync("G4 P0.1");
        Assert.Equal("ok", response);
    }

    [Fact]
    public async Task G54_to_G59_SwitchCoordSystem()
    {
        // Set G55 offset
        _machine.WorkOffsets[(2 - 1) * 3] = 10;     // G55 X offset = 10
        _machine.WorkOffsets[(2 - 1) * 3 + 1] = 20;  // G55 Y offset = 20

        await _interpreter.ExecuteLineAsync("G55");
        Assert.Equal(2, _machine.ActiveCoordSystem);
    }

    [Fact]
    public async Task M3_SpindleCW_SetsState()
    {
        var (response, _) = await _interpreter.ExecuteLineAsync("M3 S5000");
        Assert.Equal("ok", response);
        Assert.True(_machine.SpindleCW);
        Assert.False(_machine.SpindleCCW);
        Assert.Equal(5000, _machine.SpindleRPM);
    }

    [Fact]
    public async Task M5_SpindleStop_ClearsState()
    {
        _machine.SetSpindleState(cw: true, ccw: false);
        var (response, _) = await _interpreter.ExecuteLineAsync("M5");
        Assert.Equal("ok", response);
        Assert.False(_machine.SpindleCW);
        Assert.False(_machine.SpindleCCW);
    }

    [Fact]
    public async Task M7_M8_Coolant_SetsState()
    {
        var (_, _) = await _interpreter.ExecuteLineAsync("M7");
        Assert.True(_machine.MistCoolant);
        Assert.False(_machine.FloodCoolant);

        var (_, _) = await _interpreter.ExecuteLineAsync("M8");
        Assert.True(_machine.MistCoolant);
        Assert.True(_machine.FloodCoolant);
    }

    [Fact]
    public async Task M9_CoolantOff_ClearsState()
    {
        _machine.MistCoolant = true;
        _machine.FloodCoolant = true;
        var (_, _) = await _interpreter.ExecuteLineAsync("M9");
        Assert.False(_machine.MistCoolant);
        Assert.False(_machine.FloodCoolant);
    }

    [Fact]
    public async Task G20_Inches_ConvertsToMm()
    {
        await _interpreter.ExecuteLineAsync("G20");
        Assert.False(_machine.IsMetric);

        var (_, _) = await _interpreter.ExecuteLineAsync("G1 X0.5 F5000");
        // 0.5 inches = 12.7 mm
        Assert.True(Math.Abs(_machine.X - 12.7) < 1.0,
            $"Expected X ~12.7, got {_machine.X}");
    }

    [Fact]
    public async Task G21_Millimeter_KeepsMm()
    {
        await _interpreter.ExecuteLineAsync("G21");
        Assert.True(_machine.IsMetric);

        var (_, _) = await _interpreter.ExecuteLineAsync("G1 X5 F5000");
        Assert.Equal(5, _machine.X, 0.01);
    }

    [Fact]
    public async Task G17_XY_Plane_SetsPlane()
    {
        var (_, _) = await _interpreter.ExecuteLineAsync("G17");
        Assert.Equal(17, _machine.Plane);
    }

    [Fact]
    public async Task G18_XZ_Plane_SetsPlane()
    {
        var (_, _) = await _interpreter.ExecuteLineAsync("G18");
        Assert.Equal(18, _machine.Plane);
    }

    [Fact]
    public async Task G19_YZ_Plane_SetsPlane()
    {
        var (_, _) = await _interpreter.ExecuteLineAsync("G19");
        Assert.Equal(19, _machine.Plane);
    }

    [Fact]
    public async Task G28_GoHome_MovesToOrigin()
    {
        await _interpreter.ExecuteLineAsync("G0 X10 Y5 Z2");
        var (_, _) = await _interpreter.ExecuteLineAsync("G28");
        Assert.Equal(0, _machine.X, 0.01);
        Assert.Equal(0, _machine.Y, 0.01);
        Assert.Equal(0, _machine.Z, 0.01);
    }

    [Fact]
    public async Task T_ToolChange_SetsToolIndex()
    {
        var (_, _) = await _interpreter.ExecuteLineAsync("T5");
        Assert.Equal(5, _machine.ToolIndex);
    }

    [Fact]
    public async Task MultipleCommands_OneLine_ProcessesAll()
    {
        var (response, _) = await _interpreter.ExecuteLineAsync("G90 G21 G17");
        Assert.Equal("ok", response);
        Assert.True(_machine.IsAbsoluteMode);
        Assert.True(_machine.IsMetric);
        Assert.Equal(17, _machine.Plane);
    }

    [Fact]
    public async Task SemicolonComment_Ignored()
    {
        var (response, _) = await _interpreter.ExecuteLineAsync("G1 X5 F5000 ; move to X5");
        Assert.Equal("ok", response);
        Assert.Equal(5, _machine.X, 0.01);
    }

    [Fact]
    public async Task WhiteSpace_Trimmed()
    {
        var (response, _) = await _interpreter.ExecuteLineAsync("  G1 X5 Y5 F5000  ");
        Assert.Equal("ok", response);
        Assert.Equal(5, _machine.X, 0.01);
        Assert.Equal(5, _machine.Y, 0.01);
    }
}
