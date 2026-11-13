/*
 * LatheAirRunRealMachineTests.cs - part of GrblPilot real-hardware tests
 *
 * The console's dialogue, end to end, on the real controller — in the air. The sequence is read from
 * the same Korean lines an operator says, transpiled by the console's own CAM, and streamed through
 * the app's one streaming path (IJobRunner). The spindle is left alone (M3/M5 absent), the work zero
 * is taken at the machine's current position so the run only moves the small box it needs, rapids
 * are held to 25%, and the run puts the machine back where it started, restores the work offset and
 * the controller's lathe-mode setting.
 *
 * This test streams a whole program, which the ordinary real-machine tests deliberately do not. It
 * needs its own opt-in (GRBLPILOT_REAL_AIRRUN=1) and an operator at the machine: no material, no
 * tool, hand on the stop.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.Core.Protocol;
using GrblPilot.Core.Safety;
using GrblPilot.Infrastructure;
using Xunit.Abstractions;

namespace GrblPilot.RealMachineTests;

/// <summary>
/// A face-and-turn sequence built the way the console builds it, run through the controller in the
/// air, and returned to the position it started from.
/// </summary>
public class LatheAirRunRealMachineTests(ITestOutputHelper output)
{
    private const double ReturnToleranceMm = 0.05;
    private const double ZeroToleranceMm = 0.01;
    private const double SettleToleranceMm = 0.001;
    private const int LatheModeSetting = 32;
    private const int SlowRapidPercent = 25;

    private static readonly TimeSpan ProgramTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The numbers the console would have: a 20 mm bar, 1 mm off the face, then outside diameter
    /// down to 18 mm over 8 mm. The spindle speed is zero on purpose — that is what keeps M3/M5 out.
    /// The feeds are set by hand (feed 150 against the wizard's 200) because an air run is watched
    /// by a person, not timed; the plunge stays slow enough to watch as well.
    /// </summary>
    private static readonly LatheParameters Settings = new()
    {
        StockDiameter = 20,
        StockLength = 30,
        StartDiameter = 20,
        EndDiameter = 18,
        Length = 8,
        Depth = 1,
        StepDown = 1,
        FeedRate = 150,
        PlungeFeedRate = 75,
        Clearance = 2,
        SpindleRpm = 0,
    };

    [RealMachineAirRunFact]
    public async Task A_dialogue_face_and_turn_sequence_runs_in_the_air_and_returns_to_its_start()
    {
        LatheSequence sequence = FaceAndTurn();
        LatheProgram program = new LatheTranspiler(new LatheProgramGenerator()).Transpile(sequence);

        program.IsValid.Should().BeTrue($"the console's own program must be valid, was {program.Error}");
        program.Lines.Should().NotContain(line => SpindleOrCoolant(line),
            "an air run leaves the spindle and coolant alone");

        LatheAirRun.Refusals(program, LatheAirRunEnvelope.Standard).Should().BeEmpty(
            "a program outside the cleared box must be refused before it is sent");

        output.WriteLine($"air run: {program.Lines.Count} lines, {program.Passes} passes");
        foreach (string line in program.Lines)
            output.WriteLine($"  | {line}");

        var protocol = new GrblProtocol(new NullCommunicationStream());
        var runner = new JobRunner(protocol, new GCodeStreamer(protocol));
        var comms = new CommunicationService(
            [new TelnetStreamConnector(new StreamFactory(), RealMachineEndpoint.StreamType,
                                       RealMachineEndpoint.Port)],
            protocol);

        double originalLatheMode = double.NaN;
        Point6D? previousG54 = null;
        Point6D? startWork = null;

        try
        {
            await comms.ConnectAsync(RealMachineEndpoint.StreamType, RealMachineEndpoint.ConnectionString);

            comms.ActiveStream?.IsOpen.Should().BeTrue(
                $"cannot open {RealMachineEndpoint.ConnectionString}: {comms.LastError ?? "no answer"}");

            ControllerIdentity? identity = await protocol.GetIdentityAsync();
            identity.Should().NotBeNull("the machine must identify itself before it is asked to move");
            output.WriteLine($"controller: {identity!.Version}");

            ControllerState start = await WaitForIdleAsync(protocol, IdleTimeout);
            output.WriteLine($"start: MPos {Format(start.MachinePosition)} / WPos {Format(start.ComputedWorkPosition)}");

            previousG54 = await ReadG54Async(protocol);
            originalLatheMode = await SetLatheModeAsync(protocol, 2);
            await RequireDiameterModeAsync(protocol);

            // Take the work zero where the machine stands. The program is written in work
            // coordinates, so without this the first rapid would run to whatever the last job left
            // in G54 — that is what made the first attempt drop 48 mm through Z.
            await RunSetupAsync(runner, ["G21", "G90", "G54", "G10 L20 P0 X0 Y0 Z0"]);
            ControllerState zeroed = await WaitForIdleAsync(protocol, IdleTimeout);
            startWork = zeroed.ComputedWorkPosition;

            output.WriteLine($"work zero: WPos {Format(startWork.Value)} (taken at the current position)");
            RequireWorkZero(startWork.Value);

            await protocol.SetRapidOverrideAsync(SlowRapidPercent);
            output.WriteLine($"rapid override: {SlowRapidPercent}% until the run ends");
            output.WriteLine($"$32: {originalLatheMode:0} -> 2 (restored when the run ends)");

            runner.LoadProgram(program.Lines, "lathe air run");
            await runner.StartAsync().WaitAsync(ProgramTimeout);
            runner.State.Should().Be(JobState.Completed,
                "every line must be acknowledged — an error or an alarm ends the run");

            ControllerState cut = await WaitForIdleAsync(protocol, IdleTimeout);
            output.WriteLine($"after the cut: state {cut.State}, MPos {Format(cut.MachinePosition)} / " +
                             $"WPos {Format(cut.ComputedWorkPosition)}");

            IReadOnlyList<string> returnLines = LatheAirRun.ReturnProgram(startWork.Value);
            runner.LoadProgram(returnLines, "return to start");
            await runner.StartAsync().WaitAsync(ProgramTimeout);
            runner.State.Should().Be(JobState.Completed, "the return program must run to its end");

            ControllerState home = await WaitForIdleAsync(protocol, IdleTimeout);
            Point6D returned = home.ComputedWorkPosition;

            output.WriteLine($"end: state {home.State}, MPos {Format(home.MachinePosition)} / " +
                             $"WPos {Format(returned)}");

            returned.X.Should().BeApproximately(startWork.Value.X, ReturnToleranceMm,
                "the return is in the work coordinates the start was read in");
            returned.Z.Should().BeApproximately(startWork.Value.Z, ReturnToleranceMm);
            returned.Y.Should().BeApproximately(startWork.Value.Y, ReturnToleranceMm,
                "the lathe program does not touch Y");

            home.State.Should().Be(ControllerStatus.Idle);
        }
        finally
        {
            await RestoreAsync(protocol, comms, runner, originalLatheMode, previousG54, startWork);
            await comms.DisconnectAsync();
            protocol.Dispose();
        }
    }

    /// <summary>The console's dialogue: the operator says two lines, the parser reads them.</summary>
    private static LatheSequence FaceAndTurn()
    {
        var parser = new LatheCommandParser();

        return new LatheSequence
        {
            Settings = Settings,
            Steps =
            [
                Parse(parser, "단면 1"),
                Parse(parser, "외경 20 18 8"),
            ],
        };
    }

    private static LatheStep Parse(LatheCommandParser parser, string line) =>
        parser.Parse(line, Settings).Step
        ?? throw new InvalidOperationException($"The console could not read '{line}'.");

    /// <summary>Run a few setup blocks through the same runner the program uses.</summary>
    private static async Task RunSetupAsync(JobRunner runner, IReadOnlyList<string> lines)
    {
        runner.LoadProgram(lines, "air run setup");
        await runner.StartAsync().WaitAsync(ProgramTimeout);

        runner.State.Should().Be(JobState.Completed, "the setup blocks must be acknowledged");
    }

    /// <summary>
    /// The one gate the air run may not pass without: the program is in work coordinates, so it is
    /// not sent unless the zero reads 0,0,0. This is the same rule the guarded session enforces
    /// with <see cref="MotionSafetyException"/> before any jog.
    /// </summary>
    private static void RequireWorkZero(Point6D work)
    {
        if (Math.Abs(work.X) > ZeroToleranceMm || Math.Abs(work.Y) > ZeroToleranceMm ||
            Math.Abs(work.Z) > ZeroToleranceMm)
            throw new MotionSafetyException(
                $"The work zero did not take: WPos {Format(work)} is not 0,0,0 — the program was not sent.");
    }

    /// <summary>The G54 offset as it stands, so the run can put it back.</summary>
    private static async Task<Point6D?> ReadG54Async(GrblProtocol protocol)
    {
        IReadOnlyDictionary<string, Point6D> offsets = await protocol.LoadWorkOffsetsAsync();
        return offsets.TryGetValue("G54", out Point6D g54) ? g54 : null;
    }

    /// <summary>Write the lathe-mode setting and answer the value it had before.</summary>
    private static async Task<double> SetLatheModeAsync(GrblProtocol protocol, double value)
    {
        IReadOnlyList<ControllerSetting> settings = await protocol.LoadSettingsAsync();
        ControllerSetting? latheMode = settings.FirstOrDefault(s => s.Id == LatheModeSetting);

        double previous = latheMode is null
            ? 0
            : double.Parse(latheMode.Value, NumberStyles.Float, CultureInfo.InvariantCulture);

        await protocol.SaveSettingAsync(LatheModeSetting, value);

        IReadOnlyList<ControllerSetting> after = await protocol.LoadSettingsAsync();
        double written = double.Parse(after.First(s => s.Id == LatheModeSetting).Value,
                                      NumberStyles.Float, CultureInfo.InvariantCulture);
        written.Should().Be(value, $"the controller must take ${LatheModeSetting}={value:0}");

        return previous;
    }

    /// <summary>G7 is the program's frame; a controller that refuses it must not be sent the program.</summary>
    private static async Task RequireDiameterModeAsync(GrblProtocol protocol)
    {
        string answer = await protocol.SendAndWaitAsync("G7");

        answer.Should().NotContain("error",
            $"the controller answered '{answer}' to G7 — the lathe program's frame is not available");
    }

    /// <summary>
    /// Best effort after the run: put the tool back, reset the rapid override, put the work offset
    /// and the lathe-mode setting back the way they were. A failure here is written down rather than
    /// thrown over the run's own result, because the machine may be in alarm and nothing sent now
    /// would be acknowledged.
    /// </summary>
    private async Task RestoreAsync(GrblProtocol protocol, ICommunicationService comms, JobRunner runner,
                                    double originalLatheMode, Point6D? previousG54, Point6D? startWork)
    {
        try
        {
            if (commsOpen() && startWork is { } start)
            {
                ControllerState state = await WaitForIdleAsync(protocol, TimeSpan.FromSeconds(10));
                if (state.State == ControllerStatus.Idle)
                {
                    runner.LoadProgram(LatheAirRun.ReturnProgram(start), "return to start (finally)");
                    await runner.StartAsync().WaitAsync(ProgramTimeout);
                }
            }
        }
        catch (Exception ex)
        {
            output.WriteLine($"could not return to the start: {ex.Message}");
        }

        try
        {
            if (commsOpen())
                await protocol.SetRapidOverrideAsync(100);
        }
        catch (Exception ex)
        {
            output.WriteLine($"could not reset the rapid override: {ex.Message}");
        }

        try
        {
            if (commsOpen() && previousG54 is { } g54)
            {
                await protocol.SaveWorkOffsetAsync("G54", g54);
                output.WriteLine($"G54 restored to {Format(g54)}");
            }
        }
        catch (Exception ex)
        {
            output.WriteLine($"could not restore G54: {ex.Message} — set it by hand");
        }

        try
        {
            if (commsOpen() && double.IsFinite(originalLatheMode))
            {
                await protocol.SaveSettingAsync(LatheModeSetting, originalLatheMode);
                output.WriteLine($"$32 restored to {originalLatheMode:0}");
            }
        }
        catch (Exception ex)
        {
            output.WriteLine($"could not restore ${LatheModeSetting}: {ex.Message} — set it by hand");
        }

        bool commsOpen() => comms.ActiveStream?.IsOpen == true;
    }

    /// <summary>Ask for a status report and wait for the answer this request caused.</summary>
    private static async Task<ControllerState> ReadStateAsync(IControllerProtocol protocol, TimeSpan timeout)
    {
        var tcs = new TaskCompletionSource<ControllerState>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnState(object? sender, ControllerState state) => tcs.TrySetResult(state);

        protocol.StateChanged += OnState;
        try
        {
            await protocol.StatusReportAsync();
            return await tcs.Task.WaitAsync(timeout);
        }
        finally
        {
            protocol.StateChanged -= OnState;
        }
    }

    /// <summary>Poll until the machine reports Idle and two reports put it in the same place.</summary>
    private static async Task<ControllerState> WaitForIdleAsync(IControllerProtocol protocol, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        Point6D? previous = null;
        int settled = 0;
        ControllerState last = new();

        while (DateTime.UtcNow < deadline)
        {
            last = await ReadStateAsync(protocol, TimeSpan.FromSeconds(5));

            if (last.IsAlarmed)
                throw new InvalidOperationException(
                    $"The controller alarmed (state {last.State}); stop and clear it at the machine.");

            if (last.State == ControllerStatus.Idle)
            {
                Point6D position = last.ComputedWorkPosition;

                if (previous is { } p && Distance(p, position) <= SettleToleranceMm)
                {
                    if (++settled >= 2)
                        return last;
                }
                else
                {
                    settled = 0;
                }

                previous = position;
            }
            else
            {
                settled = 0;
                previous = null;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException(
            $"The machine did not come to rest within {timeout.TotalSeconds:0} s (last state {last.State}).");
    }

    private static double Distance(Point6D a, Point6D b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)));

    private static string Format(Point6D p) =>
        FormattableString.Invariant($"X{p.X:0.###} Y{p.Y:0.###} Z{p.Z:0.###}");

    private static bool SpindleOrCoolant(string line)
    {
        string block = line.TrimStart();

        if (!block.StartsWith('M'))
            return false;

        int end = 1;
        while (end < block.Length && char.IsDigit(block[end]))
            end++;

        // M30 ends the program; M3/M4/M7/M8 switch something on. Read the whole code, or M30
        // would read as a spindle start.
        return block[1..end] is "3" or "4" or "7" or "8";
    }
}
