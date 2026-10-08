using Xunit;

namespace GrblPilot.Simulator.Tests;

/// <summary>
/// CLI 인자 해석. 수동 테스트용 `--plan-buffer 1`(라인 단위 동기)이 여기서 고정된다 —
/// 앱의 진행 표시를 축 이송에 붙여 놓고 보려면 planner 가 한 블록만 앞서가야 한다.
/// </summary>
public class SimulatorArgsTests
{
    [Fact]
    public void PlanBufferOption_SetsThePlannerDepth()
    {
        var config = new SimulatorConfig();

        string? error = SimulatorArgs.Apply(["--plan-buffer", "1"], config);

        Assert.Null(error);
        Assert.Equal(1, config.PlanBufferSize);
    }

    [Fact]
    public void DefaultPlanBuffer_MatchesARealControllersDepth()
    {
        var config = new SimulatorConfig();

        string? error = SimulatorArgs.Apply([], config);

        Assert.Null(error);
        Assert.Equal(15, config.PlanBufferSize);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("many")]
    public void PlanBufferOption_RejectsAnythingBelowOneBlock(string value)
    {
        var config = new SimulatorConfig();

        string? error = SimulatorArgs.Apply(["--plan-buffer", value], config);

        Assert.NotNull(error);
        Assert.Equal(15, config.PlanBufferSize);
    }

    [Fact]
    public void PlanBufferOption_WithoutAValue_IsAnError()
    {
        var config = new SimulatorConfig();

        string? error = SimulatorArgs.Apply(["--plan-buffer"], config);

        Assert.NotNull(error);
        Assert.Equal(15, config.PlanBufferSize);
    }

    [Fact]
    public void PortOption_OverridesTheConfiguredPort()
    {
        var config = new SimulatorConfig { Port = 2323 };

        string? error = SimulatorArgs.Apply(["--port", "2324"], config);

        Assert.Null(error);
        Assert.Equal(2324, config.Port);
    }

    [Fact]
    public void UnknownOption_IsReportedInsteadOfIgnored()
    {
        var config = new SimulatorConfig();

        string? error = SimulatorArgs.Apply(["--nonsense"], config);

        Assert.NotNull(error);
        Assert.Contains("--nonsense", error);
    }

    [Fact]
    public void HelpAndVersion_AreLeftToTheProgram()
    {
        var config = new SimulatorConfig();

        Assert.Null(SimulatorArgs.Apply(["--help"], config));
        Assert.Null(SimulatorArgs.Apply(["-v"], config));
    }
}
