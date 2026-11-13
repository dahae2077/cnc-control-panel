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
 * tool, hand on the stop. The long serpentine run that exercises the flow control at the
 * controller's own pace is LatheAirRunLongStreamRealMachineTests.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using Xunit.Abstractions;

namespace GrblPilot.RealMachineTests;

/// <summary>
/// A face-and-turn sequence built the way the console builds it, run through the controller in the
/// air, and returned to the position it started from.
/// </summary>
public class LatheAirRunRealMachineTests(ITestOutputHelper output)
{
    private static readonly TimeSpan ProgramTimeout = TimeSpan.FromMinutes(2);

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
        program.Lines.Should().NotContain(line => AirRunSupport.SpindleOrCoolant(line),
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

            ControllerState start = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            output.WriteLine($"start: MPos {AirRunSupport.Format(start.MachinePosition)} / " +
                             $"WPos {AirRunSupport.Format(start.ComputedWorkPosition)}");

            previousG54 = await AirRunSupport.ReadG54Async(protocol);
            originalLatheMode = await AirRunSupport.SetLatheModeAsync(protocol, 2);
            await AirRunSupport.RequireDiameterModeAsync(protocol);

            // Take the work zero where the machine stands. The program is written in work
            // coordinates, so without this the first rapid would run to whatever the last job left
            // in G54 — that is what made the first attempt drop 48 mm through Z.
            await AirRunSupport.RunProgramAsync(runner, AirRunSupport.WorkZeroBlocks, "air run setup",
                                                ProgramTimeout);
            ControllerState zeroed = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            startWork = zeroed.ComputedWorkPosition;

            output.WriteLine($"work zero: WPos {AirRunSupport.Format(startWork.Value)} (taken at the current position)");
            AirRunSupport.RequireWorkZero(startWork.Value);

            await protocol.SetRapidOverrideAsync(AirRunSupport.SlowRapidPercent);
            output.WriteLine($"rapid override: {AirRunSupport.SlowRapidPercent}% until the run ends");
            output.WriteLine($"$32: {originalLatheMode:0} -> 2 (restored when the run ends)");

            runner.LoadProgram(program.Lines, "lathe air run");
            await runner.StartAsync().WaitAsync(ProgramTimeout);
            runner.State.Should().Be(JobState.Completed,
                "every line must be acknowledged — an error or an alarm ends the run");

            ControllerState cut = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            output.WriteLine($"after the cut: state {cut.State}, " +
                             $"MPos {AirRunSupport.Format(cut.MachinePosition)} / " +
                             $"WPos {AirRunSupport.Format(cut.ComputedWorkPosition)}");

            IReadOnlyList<string> returnLines = LatheAirRun.ReturnProgram(startWork.Value);
            runner.LoadProgram(returnLines, "return to start");
            await runner.StartAsync().WaitAsync(ProgramTimeout);
            runner.State.Should().Be(JobState.Completed, "the return program must run to its end");

            ControllerState home = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            Point6D returned = home.ComputedWorkPosition;

            output.WriteLine($"end: state {home.State}, MPos {AirRunSupport.Format(home.MachinePosition)} / " +
                             $"WPos {AirRunSupport.Format(returned)}");

            returned.X.Should().BeApproximately(startWork.Value.X, AirRunSupport.ReturnToleranceMm,
                "the return is in the work coordinates the start was read in");
            returned.Z.Should().BeApproximately(startWork.Value.Z, AirRunSupport.ReturnToleranceMm);
            returned.Y.Should().BeApproximately(startWork.Value.Y, AirRunSupport.ReturnToleranceMm,
                "the lathe program does not touch Y");

            home.State.Should().Be(ControllerStatus.Idle);
        }
        finally
        {
            await AirRunSupport.RestoreAsync(output, protocol, comms, runner, ProgramTimeout,
                                             originalLatheMode, previousG54, startWork);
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
}
