using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Viewer;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Machine;

namespace GrblPilot.Core.Tests.GCode.Viewer;

/// <summary>
/// The machine model used to be a model nobody fed: positions and travel stayed zero, so a program
/// reading <c>#5001</c> or asking for another work coordinate system saw a machine at the origin
/// with no limits. These pin the mirror that keeps it current.
/// </summary>
public class MachineModelUpdaterTests
{
    private readonly IGrblProtocol _grbl = Substitute.For<IGrblProtocol>();
    private readonly IJobRunner _jobs = Substitute.For<IJobRunner>();
    private readonly MachineState _state = new();

    private MachineModelUpdater CreateUpdater() => new(_grbl, _state, _jobs);

    private void SendReport(Action<GrblStateReport> configure)
    {
        var report = new GrblStateReport();
        configure(report);
        _grbl.StatusReportReceived += Raise.Event<EventHandler<GrblStateReport>>(_grbl, report);
    }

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
    public async Task RefreshTravel_ReadsTheTravelLimits()
    {
        _grbl.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<GrblSettingDetail>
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
        _grbl.LoadSettingsAsync(Arg.Any<CancellationToken>())
            .Returns<IReadOnlyList<GrblSettingDetail>>(_ => throw new TimeoutException("no answer"));

        using var updater = CreateUpdater();

        (await updater.RefreshTravelAsync()).Should().BeFalse();
        _state.MaxTravel.X.Should().Be(0d);
    }

    [Fact]
    public async Task FirstStatusReport_AsksForTheTravelLimitsOnce()
    {
        _grbl.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<GrblSettingDetail>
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
        await _grbl.Received(1).LoadSettingsAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StatusReport_WhileAProgramRuns_DoesNotReadSettings()
    {
        // Command traffic during a job breaks the stream: the settings commands answer with "ok"
        // too, and the job reads those as the acknowledgements of its own lines.
        _grbl.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<GrblSettingDetail>
        {
            Setting(130, "200.000")
        });
        _jobs.State.Returns(JobState.Running);

        using var updater = CreateUpdater();

        SendReport(r => r.MachinePosition = new Point6D { X = 1d });
        SendReport(r => r.MachinePosition = new Point6D { X = 2d });
        await Task.Delay(100);

        await _grbl.DidNotReceive().LoadSettingsAsync(Arg.Any<CancellationToken>());
        _state.MaxTravel.X.Should().Be(0d);
    }

    [Fact]
    public async Task StatusReport_AfterTheProgramRuns_StillReadsTheTravelLimits()
    {
        _grbl.LoadSettingsAsync(Arg.Any<CancellationToken>()).Returns(new List<GrblSettingDetail>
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

        await _grbl.DidNotReceive().LoadSettingsAsync(Arg.Any<CancellationToken>());
    }

    private static GrblSettingDetail Setting(int id, string value) => new(id, value);
}
