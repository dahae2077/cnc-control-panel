using System.Globalization;
using Xunit;

namespace GrblPilot.Simulator.Tests;

public class ResponseBuilderTests
{
    private readonly SimulatorConfig _config;
    private readonly VirtualMachine _machine;
    private readonly ResponseBuilder _builder;

    public ResponseBuilderTests()
    {
        _config = new SimulatorConfig
        {
            FirmwareVersion = "1.1f",
            FirmwareBuild = "20230401",
            Identity = "grblHAL",
            Axes = 3,
            PlanBufferSize = 15,
            RxBufferSize = 128,
            MaxTravelX = 300,
            MaxTravelY = 200,
            MaxTravelZ = 100,
            MaxFeedRate = 2000,
            RapidFeedRate = 5000,
            SpindleMaxRPM = 12000
        };
        _machine = new VirtualMachine(_config);
        _builder = new ResponseBuilder(_machine, _config);
    }

    [Fact]
    public void WelcomeMessage_Contains_FirmwareAndBuild()
    {
        var msg = _builder.WelcomeMessage;
        Assert.Contains("grblHAL", msg);
        Assert.Contains("20230401", msg);
        Assert.Contains("['$' or '$I' for help]", msg);
    }

    [Fact]
    public void BuildStatusReport_IdleState_HasCorrectFormat()
    {
        var report = _builder.BuildStatusReport();

        // Must start with < and end with >
        Assert.StartsWith("<", report);
        Assert.EndsWith(">", report);

        // Must contain all required fields
        Assert.Contains("Idle", report);
        Assert.Contains("MPos:", report);
        Assert.Contains("Bf:", report);
        Assert.Contains("FS:", report);
        Assert.Contains("WCO:", report);
        Assert.Contains("Ov:", report);
        Assert.Contains("A:", report);

        // Fields separated by |
        int pipeCount = report.Count(c => c == '|');
        Assert.True(pipeCount >= 5, $"Expected >= 5 pipe separators, got {pipeCount}");
    }

    [Fact]
    public void BuildStatusReport_ReflectsMachinePosition()
    {
        _machine.MoveTo(100.5, 50.25, 10.125);
        _machine.FeedRate = 500;
        _machine.SpindleRPM = 8000;

        var report = _builder.BuildStatusReport();
        Assert.Contains("MPos:100.500,50.250,10.125", report);
        Assert.Contains("FS:500.0,8000", report);
    }

    /// <summary>
    /// WCO 는 "기계좌표 - 작업좌표" 다. 공작물 원점이 기계 +10 에 있으면 +10 을 보고해야 받는 쪽이
    /// WPos = MPos - WCO 로 0 을 얻는다. 부호를 뒤집어 보내면 10mm 지점이 20 으로 읽힌다 — DRO 의 0 을
    /// 누른 뒤 화면에 MPos 의 두 배가 뜨던 증상이 정확히 그것이었다.
    /// </summary>
    [Fact]
    public void BuildStatusReport_ReportsTheWorkOffsetWithItsSign()
    {
        _machine.WorkOffsets[0] = 10;   // G54 X 원점이 기계 +10 에 있다
        _machine.G92OffsetX = 2.5;      // 임시 오프셋도 합에 들어간다

        var report = _builder.BuildStatusReport();

        Assert.Contains("WCO:12.500,0.000,0.000", report);
    }

    [Fact]
    public void BuildStatusReport_ReflectsSpindleState()
    {
        _machine.SetSpindleState(cw: true, ccw: false);
        var report = _builder.BuildStatusReport();
        Assert.Contains("A:S", report);
    }

    [Fact]
    public void BuildStatusReport_ReflectsCoolantState()
    {
        _machine.MistCoolant = true;
        _machine.FloodCoolant = false;
        _machine.SetSpindleState(cw: false, ccw: false);

        var report = _builder.BuildStatusReport();
        Assert.Contains("A:M", report);

        _machine.FloodCoolant = true;
        report = _builder.BuildStatusReport();
        Assert.Contains("A:MF", report);
    }

    [Fact]
    public void BuildStatusReport_AlarmState_IncludesAlarmCode()
    {
        _machine.SetState(GrblState.Alarm, alarmCode: 5);

        var report = _builder.BuildStatusReport();
        Assert.Contains("Alarm:5", report);
    }

    [Fact]
    public void BuildStatusReport_OverrideValues_Reflected()
    {
        _machine.FeedOverride = 150;
        _machine.RapidOverride = 50;
        _machine.SpindleOverride = 80;

        var report = _builder.BuildStatusReport();
        Assert.Contains("Ov:150,50,80", report);
    }

    [Fact]
    public void InfoLegacy_Returns_CorrectFormat()
    {
        var info = _builder.InfoLegacy;
        Assert.StartsWith("[$I:", info);
        Assert.Contains("grblHAL", info);
        Assert.EndsWith("]", info);
    }

    [Fact]
    public void InfoExtended_Returns_ValidLines()
    {
        var lines = _builder.InfoExtended;
        Assert.True(lines.Length >= 5, $"Expected >=5 lines, got {lines.Length}");

        // First line should be VER
        Assert.StartsWith("[VER:", lines[0]);
        // Second line should be AXS
        Assert.StartsWith("[AXS:", lines[1]);
        // Last line should be ok
        Assert.Equal("ok", lines[^1]);
    }

    [Fact]
    public void GetSettings_Returns_ValidLines()
    {
        var lines = _builder.GetSettings();
        Assert.True(lines.Length >= 25, $"Expected >=25 settings, got {lines.Length}");

        // First setting: $0
        Assert.StartsWith("$0=", lines[0]);
        // Last line: ok
        Assert.Equal("ok", lines[^1]);

        // All non-ok lines should start with $
        foreach (var line in lines.Take(lines.Length - 1))
        {
            Assert.True(line.StartsWith("$") || line == "ok",
                $"Expected line to start with $ or be 'ok': {line}");
        }
    }

    [Fact]
    public void ParserState_Contains_GC_Format()
    {
        _machine.IsMetric = true;
        _machine.IsAbsoluteMode = true;
        _machine.ActiveCoordSystem = 1;
        _machine.Plane = 17;

        var state = _builder.ParserState;
        Assert.StartsWith("[GC:", state);
        Assert.EndsWith("]", state);
        Assert.Contains("G54", state);
        Assert.Contains("G17", state);
        Assert.Contains("G90", state);
        Assert.Contains("G21", state);
    }

    [Fact]
    public void GetNgcParameters_Returns_G54ToG59()
    {
        var lines = _builder.GetNgcParameters();
        Assert.Contains(lines, l => l.StartsWith("[G54:"));
        Assert.Contains(lines, l => l.StartsWith("[G55:"));
        Assert.Contains(lines, l => l.StartsWith("[G56:"));
        Assert.Contains(lines, l => l.StartsWith("[G57:"));
        Assert.Contains(lines, l => l.StartsWith("[G58:"));
        Assert.Contains(lines, l => l.StartsWith("[G59:"));
        Assert.Contains(lines, l => l.StartsWith("[G92:"));
    }

    [Fact]
    public void ErrorAlarm_StaticMethods_Work()
    {
        Assert.Equal("error:20", ResponseBuilder.Error(20));
        Assert.Equal("error:1", ResponseBuilder.Error(1));
        Assert.Equal("ALARM:2", ResponseBuilder.Alarm(2));
        Assert.Equal("ok", ResponseBuilder.Ok);
    }
}
