/*
 * LatheAirRunLongStreamRealMachineTests.cs - part of GrblPilot real-hardware tests
 *
 * The air run that is long enough to see the sender's flow control. The face-and-turn run streams 18
 * lines, which fit in one planner fill, so it never waits on the controller; this one sweeps a
 * serpentine of about 800 blocks for a minute. The send is stop-and-wait, so the controller's planner
 * is what holds the acknowledgements back — and a feed hold taken while a line is still
 * unacknowledged is exactly the state the app's Pause button puts the machine in. The run is resumed
 * with cycle start, has to finish the program, return to where it started and put $32 and G54 back.
 *
 * What the pause is asked for, and why the test asks for no status report between resume and the next
 * acknowledged line: JobRunner turns any status report that says Hold into JobState.Paused. A `?` sent
 * in the moment between cycle start and the controller leaving Hold would therefore park the job
 * again, and nothing would send the cycle start that releases it. Watching CurrentLine needs no
 * report, so the resume path is left alone until the controller is running again.
 *
 * It needs both gates (GRBLPILOT_REAL_MACHINE=1 and GRBLPILOT_REAL_AIRRUN=1) and an operator at the
 * machine: no material, no tool, hand on the stop.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Diagnostics;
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
/// A long serpentine streamed through the controller at the planner's pace, paused while a line is
/// still unacknowledged, resumed with cycle start, and returned to its start.
/// </summary>
public class LatheAirRunLongStreamRealMachineTests(ITestOutputHelper output)
{
    private static readonly TimeSpan ProgramTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ProgressTimeout = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan HoldTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StateTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Line the stream has to reach before the pause is asked for — well inside the program.</summary>
    private const int PauseAfterLine = 150;

    /// <summary>How long the machine is left held: long enough to see that no more lines are sent.</summary>
    private static readonly TimeSpan PausedFor = TimeSpan.FromSeconds(2);

    [RealMachineAirRunFact]
    public async Task A_long_air_run_is_paced_by_the_planner_and_a_pause_stops_the_stream_until_resume()
    {
        LatheProgram program = SerpentineAirRun.Build();

        program.IsValid.Should().BeTrue($"the long program must be valid, was {program.Error}");
        program.Lines.Should().NotContain(line => AirRunSupport.SpindleOrCoolant(line),
            "an air run leaves the spindle and coolant alone");
        LatheAirRun.Refusals(program, LatheAirRunEnvelope.Standard).Should().BeEmpty(
            "a program outside the cleared box must be refused before it is sent");

        output.WriteLine($"long air run: {program.Lines.Count} lines, " +
                         $"{SerpentineAirRun.ProgramLengthMm:0} mm of X words " +
                         $"({SerpentineAirRun.MachineTravelMm:0} mm of travel at F{SerpentineAirRun.FeedRate:0}, " +
                         $"about {SerpentineAirRun.PlannedSeconds:0} s)");

        var protocol = new GrblProtocol(new NullCommunicationStream());
        var runner = new JobRunner(protocol, new GCodeStreamer(protocol));
        var comms = new CommunicationService(
            [new TelnetStreamConnector(new StreamFactory(), RealMachineEndpoint.StreamType,
                                       RealMachineEndpoint.Port)],
            protocol);

        int rejections = 0;
        void OnResponse(object? sender, string line)
        {
            if (protocol.ClassifyResponse(line) == ResponseKind.Rejection)
                Interlocked.Increment(ref rejections);
        }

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

            // The work zero is taken where the machine stands, exactly as the face-and-turn run does:
            // the program is in work coordinates, so it is not sent unless the zero reads 0,0,0.
            await AirRunSupport.RunProgramAsync(runner, AirRunSupport.WorkZeroBlocks, "long air run setup",
                                                ProgramTimeout);
            ControllerState zeroed = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            startWork = zeroed.ComputedWorkPosition;
            output.WriteLine($"work zero: WPos {AirRunSupport.Format(startWork.Value)}");
            AirRunSupport.RequireWorkZero(startWork.Value);

            await protocol.SetRapidOverrideAsync(AirRunSupport.SlowRapidPercent);
            output.WriteLine($"rapid override: {AirRunSupport.SlowRapidPercent}% until the run ends");

            protocol.ResponseReceived += OnResponse;

            var streamClock = Stopwatch.StartNew();
            runner.LoadProgram(program.Lines, "long air run — serpentine");
            Task run = runner.StartAsync();

            await AirRunSupport.WaitForLineAsync(runner, PauseAfterLine, ProgressTimeout);
            output.WriteLine($"streaming: {runner.CurrentLine}/{program.Lines.Count} lines after " +
                             $"{streamClock.Elapsed.TotalSeconds:0.0} s — the send is paced by the " +
                             "controller, not by the app");

            int beforePause = runner.CurrentLine;
            var pauseClock = Stopwatch.StartNew();
            await runner.PauseAsync();
            pauseClock.Stop();

            runner.State.Should().Be(JobState.Paused, "PauseAsync feed-holds the running job");

            ControllerState held = await AirRunSupport.WaitForHoldAsync(protocol, HoldTimeout);

            int atHold = runner.CurrentLine;
            Point6D heldAt = held.ComputedWorkPosition;
            output.WriteLine($"paused at line {atHold}/{program.Lines.Count}: controller {held.State}:" +
                             $"{held.Substate} {pauseClock.Elapsed.TotalSeconds:0.0} s after the hold was " +
                             $"asked for, WPos {AirRunSupport.Format(heldAt)}");

            atHold.Should().BeLessThan(program.Lines.Count,
                "a pause that lands after the last line was acknowledged is not a pause mid-stream");
            atHold.Should().BeGreaterThanOrEqualTo(beforePause, "the line counter only goes forward");

            // Stop-and-wait: one line out, no line back until it is acknowledged — and a held
            // controller withholds that acknowledgement. So the stream must stand still.
            await Task.Delay(PausedFor);
            runner.CurrentLine.Should().Be(atHold,
                "a paused job must not send another line while the controller is holding");

            ControllerState stillHeld = await AirRunSupport.ReadStateAsync(protocol, StateTimeout);
            stillHeld.State.Should().Be(ControllerStatus.Hold, "a hold lasts until cycle start");
            AirRunSupport.Distance(stillHeld.ComputedWorkPosition, heldAt)
                .Should().BeLessThanOrEqualTo(AirRunSupport.ReturnToleranceMm,
                    "the axes stand still while the job is paused");

            int resumeFrom = runner.CurrentLine;
            Task resume = runner.ResumeAsync();
            await AirRunSupport.WaitForLineAsync(runner, resumeFrom + 1, ProgressTimeout);
            output.WriteLine($"resumed at line {resumeFrom} — the line the controller was holding is " +
                             "acknowledged only after cycle start");

            await resume.WaitAsync(ProgramTimeout);
            await run.WaitAsync(ProgramTimeout);
            streamClock.Stop();

            runner.State.Should().Be(JobState.Completed,
                "every line must be acknowledged — an error or an alarm ends the run");
            runner.CurrentLine.Should().Be(program.Lines.Count);
            Volatile.Read(ref rejections).Should().Be(0, "no line may be refused");

            output.WriteLine($"streamed: {runner.CurrentLine} lines in " +
                             $"{streamClock.Elapsed.TotalSeconds:0.0} s (including the pause)");
            streamClock.Elapsed.Should().BeGreaterThan(
                TimeSpan.FromSeconds(SerpentineAirRun.PlannedSeconds * 0.75),
                "the send follows the planner — it cannot finish much before the motion does");

            ControllerState done = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            output.WriteLine($"end of the serpentine: state {done.State}, " +
                             $"MPos {AirRunSupport.Format(done.MachinePosition)} / " +
                             $"WPos {AirRunSupport.Format(done.ComputedWorkPosition)}");

            await AirRunSupport.RunProgramAsync(runner, LatheAirRun.ReturnProgram(startWork.Value),
                                               "return to start", ProgramTimeout);
            ControllerState home = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            Point6D returned = home.ComputedWorkPosition;

            output.WriteLine($"returned: state {home.State}, MPos {AirRunSupport.Format(home.MachinePosition)} / " +
                             $"WPos {AirRunSupport.Format(returned)}");

            returned.X.Should().BeApproximately(startWork.Value.X, AirRunSupport.ReturnToleranceMm,
                "the return is in the work coordinates the start was read in");
            returned.Z.Should().BeApproximately(startWork.Value.Z, AirRunSupport.ReturnToleranceMm);
            returned.Y.Should().BeApproximately(startWork.Value.Y, AirRunSupport.ReturnToleranceMm,
                "the serpentine does not touch Y");
            home.State.Should().Be(ControllerStatus.Idle);
        }
        finally
        {
            protocol.ResponseReceived -= OnResponse;
            await AirRunSupport.StopActiveRunAsync(output, runner, ProgramTimeout);
            await AirRunSupport.RestoreAsync(output, protocol, comms, runner, ProgramTimeout,
                                             originalLatheMode, previousG54, startWork);
            await comms.DisconnectAsync();
            protocol.Dispose();
        }
    }
}
