using Xunit;

namespace GrblPilot.Simulator.Tests;

public class VirtualMachineTests
{
    private readonly SimulatorConfig _config;
    private readonly VirtualMachine _machine;

    public VirtualMachineTests()
    {
        _config = new SimulatorConfig
        {
            MaxTravelX = 300, MaxTravelY = 200, MaxTravelZ = 100,
            Axes = 3
        };
        _machine = new VirtualMachine(_config);
    }

    [Fact]
    public void InitialState_Idle_AtOrigin()
    {
        Assert.Equal(GrblState.Idle, _machine.State);
        Assert.Equal(0, _machine.X);
        Assert.Equal(0, _machine.Y);
        Assert.Equal(0, _machine.Z);
    }

    [Fact]
    public void InitialState_Metric_Absolute()
    {
        Assert.True(_machine.IsMetric);
        Assert.True(_machine.IsAbsoluteMode);
    }

    [Fact]
    public void MoveTo_UpdatesPosition()
    {
        _machine.MoveTo(100, 50, 25);
        Assert.Equal(100, _machine.X);
        Assert.Equal(50, _machine.Y);
        Assert.Equal(25, _machine.Z);
    }

    [Fact]
    public void MoveTo_Clamped_ToMaxTravel()
    {
        _machine.MoveTo(500, 300, 200);
        Assert.Equal(300, _machine.X); // clamped to MaxTravelX
        Assert.Equal(200, _machine.Y); // clamped to MaxTravelY
        Assert.Equal(100, _machine.Z); // clamped to MaxTravelZ
    }

    [Fact]
    public void MoveTo_Clamped_AtZero()
    {
        _machine.MoveTo(-10, -10, -10);
        Assert.Equal(0, _machine.X);
        Assert.Equal(0, _machine.Y);
        Assert.Equal(0, _machine.Z);
    }

    [Fact]
    public void ResolveTarget_G90_Metric_ReturnsAbsolute()
    {
        _machine.IsAbsoluteMode = true;
        _machine.IsMetric = true;
        _machine.MoveTo(50, 25, 10);

        var (x, y, z) = _machine.ResolveTarget(100, 50, 25);
        Assert.Equal(100, x);
        Assert.Equal(50, y);
        Assert.Equal(25, z);
    }

    [Fact]
    public void ResolveTarget_G91_Metric_ReturnsIncremental()
    {
        _machine.IsAbsoluteMode = false;
        _machine.IsMetric = true;
        _machine.MoveTo(50, 25, 10);

        var (x, y, z) = _machine.ResolveTarget(10, -5, 3);
        Assert.Equal(60, x);  // 50 + 10
        Assert.Equal(20, y);  // 25 + (-5)
        Assert.Equal(13, z);  // 10 + 3
    }

    [Fact]
    public void WorkPosition_ReflectsOffset()
    {
        _machine.MoveTo(100, 50, 25);
        // Default G54: ActiveCoordSystem = 1, no offset
        Assert.Equal(100, _machine.WorkX, 0.001);
        Assert.Equal(50, _machine.WorkY, 0.001);
        Assert.Equal(25, _machine.WorkZ, 0.001);

        // Set G54 offset (index 0-based: (1-1)*3 = 0)
        _machine.WorkOffsets[0] = 10;   // X offset
        _machine.WorkOffsets[1] = 20;   // Y offset
        _machine.WorkOffsets[2] = 5;    // Z offset

        Assert.Equal(90, _machine.WorkX, 0.001);   // 100 - 10
        Assert.Equal(30, _machine.WorkY, 0.001);   // 50 - 20
        Assert.Equal(20, _machine.WorkZ, 0.001);   // 25 - 5
    }

    [Fact]
    public void G92Offset_AffectsWorkPosition()
    {
        _machine.MoveTo(100, 50, 25);
        _machine.G92OffsetX = 10;
        _machine.G92OffsetY = -5;

        Assert.Equal(90, _machine.WorkX, 0.001);   // 100 - 10
        Assert.Equal(55, _machine.WorkY, 0.001);   // 50 - (-5)
    }

    [Fact]
    public void SpindleState_Tracks_CW_CCW()
    {
        _machine.SetSpindleState(cw: true, ccw: false);
        Assert.True(_machine.SpindleCW);
        Assert.False(_machine.SpindleCCW);

        _machine.SetSpindleState(cw: false, ccw: true);
        Assert.False(_machine.SpindleCW);
        Assert.True(_machine.SpindleCCW);

        _machine.SetSpindleState(cw: false, ccw: false);
        Assert.False(_machine.SpindleCW);
        Assert.False(_machine.SpindleCCW);
    }

    [Fact]
    public void Reset_ClearsAllState()
    {
        _machine.MoveTo(100, 50, 25);
        _machine.FeedRate = 500;
        _machine.SpindleRPM = 8000;
        _machine.SetSpindleState(true, false);
        _machine.FloodCoolant = true;
        _machine.SetState(GrblState.Run);
        _machine.IsHomed = true;
        _machine.FeedOverride = 150;

        _machine.Reset();

        Assert.Equal(0, _machine.X);
        Assert.Equal(0, _machine.Y);
        Assert.Equal(0, _machine.Z);
        Assert.Equal(0, _machine.FeedRate);
        Assert.Equal(0, _machine.SpindleRPM);
        Assert.False(_machine.SpindleCW);
        Assert.False(_machine.FloodCoolant);
        Assert.Equal(GrblState.Idle, _machine.State);
        Assert.False(_machine.IsHomed);
        Assert.Equal(100, _machine.FeedOverride);
    }

    [Fact]
    public void FeedOverride_Adjustable()
    {
        Assert.Equal(100, _machine.FeedOverride);
        _machine.FeedOverride = 150;
        Assert.Equal(150, _machine.FeedOverride);
        _machine.FeedOverride = 50;
        Assert.Equal(50, _machine.FeedOverride);
    }

    [Fact]
    public void ActiveCoordSystem_Defaults_ToG54()
    {
        Assert.Equal(1, _machine.ActiveCoordSystem);
    }
}
