using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;
using GrblPilot.Core.Protocol;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.UnitTests.GCode.Viewer;

/// <summary>
/// The machine model used to be a model nobody fed: positions and travel stayed zero, so a program
/// reading <c>#5001</c> or asking for another work coordinate system saw a machine at the origin
/// with no limits. These pin the mirror that keeps it current.
/// </summary>
public class MachineModelUpdaterTests
{
    // The protocol implements the settings half too, so one substitute stands in for both.
    private readonly IControllerProtocol _controller = Substitute.For<IControllerProtocol>();
    private readonly IJobRunner _jobs = Substitute.For<IJobRunner>();
    private readonly MachineState _state = new();
    private readonly WorkOffsetSource _offsets = new();

    private MachineModelUpdater CreateUpdater() => new(_controller, _controller, _state, _jobs, _offsets);

    private void SendReport(Action<ControllerState> configure)
    {
        var report = new ControllerState();
        configure(report);
        _controller.StateChanged += Raise.Event<EventHandler<ControllerState>>(_controller, report);
    }

    private void SendProbe(string report) =>
        _controller.ProbeCompleted += Raise.Event<EventHandler<string>>(_controller, report);

    [Fact]
    public void StatusReport_MirrorsPositionIntoTheModel()
    {
        using var updater = CreateUpdater();

        SendReport(r => r.MachinePosition = new Point6D { X = 12.5, Y = -3d, Z = -1d });

        _state.MachinePosition.X.Should().Be(12.5);
        _state.MachinePosition.Y.Should().Be(-3d);
        _state.MachinePosition.Z.Should().Be(-1d);
    }

    [Fact]
    public void StatusReport_MirrorsSpindleAndCoolant()
    {
        using var updater = CreateUpdater();

        SendReport(r =>
        {
            r.SpindleState = 'C';
            r.Mist = true;
            r.Flood = true;
        });

        _state.SpindleState.Should().Be(SpindleState.CCW);
        _state.CoolantState.Should().HaveFlag(CoolantState.Mist);
        _state.CoolantState.Should().HaveFlag(CoolantState.Flood);
    }

    [Fact]
    public void StatusReport_RecordsTheActiveCoordinateSystem()
    {
        using var updater = CreateUpdater();

        SendReport(r => r.WorkCoordinateSystem = "G57");

        _state.ActiveCoordinateSystem.Id.Should().Be(57);
        _state.ActiveCoordinateSystem.Code.Should().Be("G57");
    }

    [Theory]
    [InlineData("")]
    [InlineData("M")]
    [InlineData("G28")]
    [InlineData("G99")]
    public void StatusReport_IgnoresCoordinateSystemsThatAreNotWorkOffsets(string code)
    {
        using var updater = CreateUpdater();

        SendReport(r => r.WorkCoordinateSystem = code);

        _state.ActiveCoordinateSystem.Id.Should().Be(54, "G54 is the default");
    }

    [Fact]
    public void StatusReport_RecordsTheCoordinateSystemsBeyondG59()
    {
        using var updater = CreateUpdater();

        SendReport(r => r.WorkCoordinateSystem = "G59.1");

        _state.ActiveCoordinateSystem.Code.Should().Be("G59.1");
        _state.ActiveCoordinateSystem.Id.Should().Be(60, "the system number plus 53: G59.1 is the seventh");
    }

    [Fact]
    public async Task RefreshTravel_ReadsTheTravelLimits()
    {
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<ControllerSetting>
        {
            Setting(130, "200.000"),
            Setting(131, "150.000"),
            Setting(132, "80.000"),
            Setting(100, "800.000"),
        });

        using var updater = CreateUpdater();

        (await updater.RefreshTravelAsync()).Should().BeTrue();

        _state.MaxTravel.X.Should().Be(200d);
        _state.MaxTravel.Y.Should().Be(150d);
        _state.MaxTravel.Z.Should().Be(80d);
    }

    /// <summary>
    /// 스핀들 범위는 설정에만 있다($31 최소, $30 최대). 슬라이더가 그 범위로 스케일되려면 여기서
    /// 읽어 모델에 넣어야 한다.
    /// </summary>
    [Fact]
    public async Task RefreshTravel_AlsoReadsTheSpindleRange()
    {
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<ControllerSetting>
        {
            Setting(30, "24000"),
            Setting(31, "500"),
        });

        using var updater = CreateUpdater();

        await updater.RefreshTravelAsync();

        _state.SpindleMaxRPM.Should().Be(24000d);
        _state.SpindleMinRPM.Should().Be(500d);
    }

    /// <summary>
    /// $30 이 0 이면 가변 주축이 없는 컨트롤러다 — 범위를 지어내지 않는다. 슬라이더가 0~0 으로
    /// 스케일되면 안 되므로 패널은 비활성으로 둔다.
    /// </summary>
    [Fact]
    public async Task RefreshTravel_WithoutAMaxSpindleSpeed_LeavesTheRangeUnset()
    {
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<ControllerSetting>
        {
            Setting(30, "0"),
            Setting(31, "100"),
        });

        using var updater = CreateUpdater();

        await updater.RefreshTravelAsync();

        _state.SpindleMaxRPM.Should().Be(0d, "the controller has no variable spindle to scale against");
        _state.SpindleMinRPM.Should().Be(0d);
    }

    [Fact]
    public void ApplyTravel_IgnoresASettingsListWithoutTravelLimits()
    {
        using var updater = CreateUpdater();

        updater.ApplyTravel([Setting(100, "800.000")]);

        _state.MaxTravel.X.Should().Be(0d);
    }

    [Fact]
    public async Task RefreshTravel_ReportsFailureWhenTheControllerDoesNotAnswer()
    {
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<ControllerSetting>>(_ => throw new TimeoutException("no answer"));

        using var updater = CreateUpdater();

        (await updater.RefreshTravelAsync()).Should().BeFalse();
        _state.MaxTravel.X.Should().Be(0d);
    }

    [Fact]
    public async Task FirstStatusReport_AsksForTheTravelLimitsOnce()
    {
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<ControllerSetting>
        {
            Setting(130, "200.000")
        });

        using var updater = CreateUpdater();

        SendReport(r => r.MachinePosition = new Point6D { X = 1d });
        SendReport(r => r.MachinePosition = new Point6D { X = 2d });

        // The load runs in the background; give it the chance to finish.
        for (int i = 0; i < 50 && _state.MaxTravel.X == 0d; i++)
            await Task.Delay(10);

        _state.MaxTravel.X.Should().Be(200d);
        await _controller.Received(1).LoadSettingsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StatusReport_WhileAProgramRuns_DoesNotReadSettings()
    {
        // Command traffic during a job breaks the stream: the settings commands answer with "ok"
        // too, and the job reads those as the acknowledgements of its own lines.
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<ControllerSetting>
        {
            Setting(130, "200.000")
        });
        _jobs.State.Returns(JobState.Running);

        using var updater = CreateUpdater();

        SendReport(r => r.MachinePosition = new Point6D { X = 1d });
        SendReport(r => r.MachinePosition = new Point6D { X = 2d });
        await Task.Delay(100);

        await _controller.DidNotReceive().LoadSettingsAsync(Arg.Any<CancellationToken>());
        _state.MaxTravel.X.Should().Be(0d);
    }

    [Fact]
    public async Task StatusReport_AfterTheProgramRuns_StillReadsTheTravelLimits()
    {
        _controller.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<ControllerSetting>
        {
            Setting(130, "200.000")
        });
        _jobs.State.Returns(JobState.Running);

        using var updater = CreateUpdater();
        SendReport(r => r.MachinePosition = new Point6D { X = 1d });

        _jobs.State.Returns(JobState.Idle);
        SendReport(r => r.MachinePosition = new Point6D { X = 2d });

        for (int i = 0; i < 50 && _state.MaxTravel.X == 0d; i++)
            await Task.Delay(10);

        _state.MaxTravel.X.Should().Be(200d, "the limits are read once the machine is free again");
    }

    [Fact]
    public async Task StatusReport_WhenTheTravelLimitsAreKnown_DoesNotReadSettings()
    {
        _state.SetMaxTravel(new Point6D { X = 300d, Y = 200d, Z = 100d });

        using var updater = CreateUpdater();

        SendReport(r => r.MachinePosition = new Point6D { X = 1d });
        await Task.Delay(100);

        await _controller.DidNotReceive().LoadSettingsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public void StatusReport_MirrorsOverridesFeedRateAndFeedHold()
    {
        using var updater = CreateUpdater();

        SendReport(r =>
        {
            r.FeedRate = 1200d;
            r.SpindleRPM = 8000d;
            r.FeedOverride = 150;
            r.SpindleOverride = 80;
            r.InputSignals = Signals.Hold;
        });

        _state.FeedRate.Should().Be(1200d);
        _state.SpindleRPM.Should().Be(8000d);
        _state.FeedOverride.Should().Be(150d);
        _state.SpindleOverride.Should().Be(80d);
        _state.FeedHold.Should().BeTrue();
    }

    [Fact]
    public void StatusReport_WithoutOverrideFields_LeavesTheDialsAtHundred()
    {
        // A report that carries no Ov: field must not drag the overrides down to zero.
        using var updater = CreateUpdater();

        SendReport(r => r.MachinePosition = new Point6D { X = 1d });

        _state.FeedOverride.Should().Be(100d);
        _state.SpindleOverride.Should().Be(100d);
        _state.FeedHold.Should().BeFalse();
    }

    [Fact]
    public void StatusReport_HoldState_HoldsFeed()
    {
        // A controller that stops on its own (feed hold, safety door) reports Hold/Door rather
        // than the Pn input, so both are a feed hold.
        using var updater = CreateUpdater();

        SendReport(r => r.State = ControllerStatus.Hold);

        _state.FeedHold.Should().BeTrue();
    }

    [Fact]
    public void StatusReport_MirrorsHomedStateAndAxes()
    {
        // A program that gates on #<_homed_state> has to see what the controller reported, so the
        // homed flag and the axes mask it came with travel into the model with everything else.
        using var updater = CreateUpdater();

        SendReport(r =>
        {
            r.HomedState = HomedState.Homed;
            r.HomedAxes = 7;
        });

        _state.HomedState.Should().Be(HomedState.Homed);
        _state.HomedAxes.Should().Be(7);
    }

    [Fact]
    public void StatusReport_WithoutHomingInformation_LeavesTheModelUnknown()
    {
        using var updater = CreateUpdater();

        SendReport(r => r.MachinePosition = new Point6D { X = 1d });

        _state.HomedState.Should().Be(HomedState.Unknown);
        _state.HomedAxes.Should().Be(0);
    }

    [Fact]
    public void ProbeReport_RecordsWhereTheProbeStopped()
    {
        // A program's G38.2 probe is answered by [PRB:…], which no part of the model used to look
        // at: #5061..#5069 and #5070 stayed at zero however many probes ran.
        using var updater = CreateUpdater();

        SendProbe("[PRB:12.5,-3.0,-1.25:1]");

        _state.ProbePosition.X.Should().Be(12.5);
        _state.ProbePosition.Y.Should().Be(-3.0);
        _state.ProbePosition.Z.Should().Be(-1.25);
        _state.ProbeSucceeded.Should().BeTrue();
    }

    [Fact]
    public void ProbeReport_ThatFoundNothing_KeepsThePositionAndClearsSuccess()
    {
        // The controller sends the report either way (":0" when the probe never tripped), so the
        // position is still where the move stopped — what changes is the result.
        using var updater = CreateUpdater();

        SendProbe("[PRB:10.0,20.0,30.0:1]");
        SendProbe("[PRB:5.0,6.0,7.0:0]");

        _state.ProbePosition.X.Should().Be(5.0);
        _state.ProbeSucceeded.Should().BeFalse();
    }

    [Fact]
    public void ProbeReport_WithoutAResultField_LeavesTheLastResultStanding()
    {
        // A line the probe reader cannot make sense of says nothing about where the probe stopped,
        // so it must not clear a result the previous probe did establish.
        using var updater = CreateUpdater();

        SendProbe("[PRB:1.0,2.0,3.0:1]");
        SendProbe("[PRB:9.0,9.0,9.0]");

        _state.ProbePosition.X.Should().Be(1.0);
        _state.ProbeSucceeded.Should().BeTrue();
    }

    [Fact]
    public void StatusReport_MirrorsTheCurrentTool()
    {
        // The controller reports which tool is loaded in every status report; a program reading
        // #5400 or #<_current_tool> has to see it.
        using var updater = CreateUpdater();

        SendReport(r => r.ToolNumber = 5);

        _state.CurrentTool.Should().Be(5);
    }

    [Fact]
    public void StatusReport_WithoutATool_LeavesTheModelUnloaded()
    {
        using var updater = CreateUpdater();

        SendReport(r => r.MachinePosition = new Point6D { X = 1d });

        _state.CurrentTool.Should().Be(0);
    }

    [Fact]
    public void StatusReport_MirrorsTheToolCode()
    {
        // The code as well as the number: a controller that names its tools reports both, and
        // #<_selected_tool> asks for the code.
        using var updater = CreateUpdater();

        SendReport(r => r.ToolCode = "probe");

        _state.ToolCode.Should().Be("probe");
    }

    [Fact]
    public void StatusReport_DerivesTheToolLengthOffsetFromTheOffsetTheControllerReports()
    {
        // §5.5: WCO = CoordinateSystemOrigin + G92Offset + ToolOffset. The controller reports the
        // sum, so what a G43 applied is the part left over — the only place the value exists.
        using var updater = CreateUpdater();

        _offsets.SetOffset(1, new Point3D(10d, 20d, -5d));   // G54
        _state.SetG92Offset(new Point6D { Z = 1d });

        SendReport(r =>
        {
            r.WorkCoordinateSystem = "G54";
            r.HasWorkCoordinateOffset = true;
            r.WorkCoordinateOffset = new Point6D { X = 10d, Y = 20d, Z = -5d + 1d - 12.5d };
        });

        _state.GetToolOffset().X.Should().Be(0d);
        _state.GetToolOffset().Y.Should().Be(0d);
        _state.GetToolOffset().Z.Should().Be(-12.5d);
    }

    [Fact]
    public void StatusReport_WithoutAWorkCoordinateSystem_UsesTheOneTheModelKnows()
    {
        // The simulator's status report carries no WCS field, so the system the origin is read for
        // is the one the model knows it is in.
        using var updater = CreateUpdater();

        _offsets.SetOffset(1, new Point3D(0d, 0d, -5d));   // G54

        SendReport(r =>
        {
            r.HasWorkCoordinateOffset = true;
            r.WorkCoordinateOffset = new Point6D { Z = -5d - 12.5d };
        });

        _state.GetToolOffset().Z.Should().Be(-12.5d);
    }

    [Fact]
    public void StatusReport_BeforeTheWorkOffsetsAreRead_LeavesTheToolOffsetAlone()
    {
        // Without the controller's $# the origin is unknown, so the whole work offset would be
        // read as tool offset. Nothing is derived until the origins are there.
        using var updater = CreateUpdater();

        SendReport(r =>
        {
            r.WorkCoordinateSystem = "G54";
            r.HasWorkCoordinateOffset = true;
            r.WorkCoordinateOffset = new Point6D { Z = -30d };
        });

        _state.GetToolOffset().Z.Should().Be(0d);
    }

    [Fact]
    public void StatusReport_WithoutAWorkCoordinateOffset_LeavesTheToolOffsetAlone()
    {
        using var updater = CreateUpdater();

        _offsets.SetOffset(1, new Point3D(10d, 0d, 0d));

        SendReport(r => r.MachinePosition = new Point6D { X = 1d });

        _state.GetToolOffset().Z.Should().Be(0d);
    }

    private static ControllerSetting Setting(int id, string value) => new(id, value);
}
