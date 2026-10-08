using Xunit;

namespace GrblPilot.Simulator.Tests;

/// <summary>
/// Probing: the controller stops the move on the probe signal rather than at the commanded end point,
/// and answers with the position it stopped at (agent/specs/grbl-protocol.md §9.1).
/// </summary>
/// <remarks>
/// The machine starts at Z=50 and the probes travel 5 mm, so every case stays inside the simulator's
/// travel (positions are clamped to 0..MaxTravel — a real machine homes to a positive corner too).
/// </remarks>
public class ProbeTests
{
    private readonly SimulatorConfig _config;
    private readonly VirtualMachine _machine;
    private readonly MovePlanner _planner;
    private readonly GCodeInterpreter _interpreter;

    public ProbeTests()
    {
        _config = new SimulatorConfig
        {
            MaxTravelX = 300, MaxTravelY = 200, MaxTravelZ = 100,
            MaxFeedRate = 2000, RapidFeedRate = 5000,
            Axes = 3,
        };
        _machine = new VirtualMachine(_config);
        _machine.MoveTo(0, 0, 50);          // the planner starts from the machine's own position
        _planner = new MovePlanner(_machine, _config);
        _interpreter = new GCodeInterpreter(_machine, _planner);
    }

    // ── Parsing ─────────────────────────────────────────

    [Fact]
    public void AProbeLine_CarriesTheAxisTheDirectionAndTheFailureMeaning()
    {
        Assert.True(GCodeInterpreter.TryParseProbe("G38.2 Z-5 F2000", out ProbeMove touch));
        Assert.False(touch.Away);
        Assert.Equal('Z', touch.Axis);
        Assert.Equal(-5d, touch.Target);
        Assert.Equal(2000d, touch.Feed);
        Assert.True(touch.AlarmOnFailure);
        Assert.True(touch.IsValid);

        Assert.True(GCodeInterpreter.TryParseProbe("g38.4 X5 F100", out ProbeMove release));
        Assert.True(release.Away);
        Assert.Equal('X', release.Axis);

        // .3/.5 are the same moves without the lockout: the failure is reported, not alarmed.
        Assert.True(GCodeInterpreter.TryParseProbe("G38.3 Z-5", out ProbeMove quiet));
        Assert.False(quiet.Away);
        Assert.False(quiet.AlarmOnFailure);
    }

    [Fact]
    public void AnOrdinaryLine_IsNotAProbe()
    {
        Assert.False(GCodeInterpreter.TryParseProbe("G1 Z-5 F100", out _));
        Assert.False(GCodeInterpreter.TryParseProbe("G38 Z-5", out _));   // no decimal suffix
        Assert.False(GCodeInterpreter.TryParseProbe("", out _));
    }

    [Fact]
    public void AProbeWithNoAxis_ParsesButIsNotRunnable() =>
        Assert.True(GCodeInterpreter.TryParseProbe("G38.2 F100", out ProbeMove probe)
                    && !probe.IsValid);

    [Fact]
    public async Task AProbeLine_IsNotAnOrdinaryMove() =>
        // The session intercepts G38 before the interpreter, so the interpreter must not quietly treat
        // one as a motion block: that would "work" while probing nothing at all.
        Assert.Equal("ok", (await _interpreter.ExecuteLineAsync("G38.2 Z-5")).response);

    // ── Running a probe ─────────────────────────────────

    [Fact]
    public async Task WithNoSurfaceConfigured_TheProbeTripsAtTheEndOfItsTravel()
    {
        (double x, double y, double z) = await ProbeAsync("G91", "G38.2 Z-5 F2000");

        Assert.Equal(45d, z, 0.001);
        Assert.Equal(45d, _machine.Z, 0.001);
        Assert.Equal(0d, _machine.X, 0.001);
    }

    [Fact]
    public async Task ASurface_StopsTheProbeWhereItTrips()
    {
        _config.ProbeSurfaceZ = 47d;

        (double x, double y, double z) = await ProbeAsync("G91", "G38.2 Z-5 F2000");

        Assert.Equal(47d, z, 0.001);        // the surface, not the commanded 45
        Assert.Equal(47d, _machine.Z, 0.001);
    }

    [Fact]
    public async Task AReleaseProbe_StopsWhereContactIsLost()
    {
        _config.ProbeSurfaceZ = 52d;        // already touching: the machine stands at 50

        (double x, double y, double z) = await ProbeAsync("G91", "G38.4 Z5 F2000");

        Assert.Equal(52d, z, 0.001);        // contact is lost at the surface, not at the commanded 55
        Assert.Equal(52d, _machine.Z, 0.001);
    }

    [Fact]
    public async Task WithoutContactWithinTheTravel_ItAlarms5()
    {
        _config.ProbeSurfaceZ = 40d;        // below the end of the commanded move

        IReadOnlyList<string> replies = await ProbeLineAsync("G91", "G38.2 Z-5 F2000");

        Assert.Equal(["ALARM:5"], replies);
        Assert.Equal(GrblState.Alarm, _machine.State);
        Assert.Equal(5, _machine.AlarmCode);
        Assert.Equal(45d, _machine.Z, 0.001);   // it travelled to its end first
    }

    [Fact]
    public async Task AProbeThatIsAlreadyTripped_Alarms4WithoutMoving()
    {
        _config.ProbeSurfaceZ = 55d;        // already past, travelling down

        IReadOnlyList<string> replies = await ProbeLineAsync("G91", "G38.2 Z-5 F2000");

        Assert.Equal(["ALARM:4"], replies);
        Assert.Equal(GrblState.Alarm, _machine.State);
        Assert.Equal(50d, _machine.Z, 0.001);
    }

    [Fact]
    public async Task ADisconnectedProbe_Alarms4()
    {
        _machine.IsProbeConnected = false;

        IReadOnlyList<string> replies = await ProbeLineAsync("G91", "G38.2 Z-5 F2000");

        Assert.Equal(["ALARM:4"], replies);
        Assert.Equal(50d, _machine.Z, 0.001);
    }

    [Fact]
    public async Task AQuietProbe_ReportsTheFailureInsteadOfLockingTheMachineOut()
    {
        _config.ProbeSurfaceZ = 40d;

        IReadOnlyList<string> replies = await ProbeLineAsync("G91", "G38.3 Z-5 F2000");

        Assert.Equal(["[PRB:0.000,0.000,45.000:0]", "ok"], replies);
        Assert.NotEqual(GrblState.Alarm, _machine.State);
        Assert.Equal(45d, _machine.Z, 0.001);
    }

    [Fact]
    public async Task AProbeWithNoAxis_IsAnError() =>
        Assert.Equal(["error:9"], await ProbeLineAsync("G91", "G38.2 F100"));

    [Fact]
    public async Task AProbeLine_CarriesItsOwnDistanceMode()
    {
        // `G91 G38.2 Z-5` is how a sender asks for a relative probe — the block sets the mode and the
        // travel together. Reading the end point without it turns a 5 mm touch-off into an absolute move.
        Assert.True(GCodeInterpreter.TryParseProbe("G91 G38.2 Z-5 F2000", out ProbeMove probe));

        IReadOnlyList<string> replies = await _interpreter.ExecuteProbeAsync(probe);
        await _planner.WaitUntilIdleAsync();

        Assert.Equal(["[PRB:0.000,0.000,45.000:1]", "ok"], replies);
        Assert.Equal(45d, _machine.Z, 0.001);
        Assert.False(_machine.IsAbsoluteMode, "the mode is modal: it stays where the line left it");
    }

    // ── Helpers ─────────────────────────────────────────

    /// <summary>Switches to the distance mode, runs the probe, and returns the position it reported.</summary>
    private async Task<(double x, double y, double z)> ProbeAsync(string mode, string line)
    {
        IReadOnlyList<string> replies = await ProbeLineAsync(mode, line);

        string report = Assert.Single(replies, reply => reply.StartsWith("[PRB:"));
        Assert.EndsWith(":1]", report);

        double[] values = report[5..^3].Split(',').Select(double.Parse).ToArray();

        return (values[0], values[1], values[2]);
    }

    /// <summary>Every line the probe answers with, in the order a sender would see them.</summary>
    private async Task<IReadOnlyList<string>> ProbeLineAsync(string mode, string line)
    {
        await _interpreter.ExecuteLineAsync(mode);
        await _planner.WaitUntilIdleAsync();

        Assert.True(GCodeInterpreter.TryParseProbe(line, out ProbeMove probe),
            $"'{line}' must parse as a probe");

        IReadOnlyList<string> replies = await _interpreter.ExecuteProbeAsync(probe);
        await _planner.WaitUntilIdleAsync();

        return replies;
    }
}
