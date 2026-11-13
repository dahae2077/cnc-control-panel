/*
 * MillingAirRunRealMachineTests.cs - part of GrblPilot real-hardware tests
 *
 * The milling console's first facing job, traced above the stock on the real controller. The job is
 * built the way the console builds it (the stock and the cutter, then the advisor's numbers), the air
 * run is the console's own (MillingAirRun.Program — every Z lifted, no M3/M5), and it is streamed
 * through the app's one streaming path (IJobRunner). The pre-flight the console would run before
 * sending is run here too: the program must stay inside the box it was measured by, carry no spindle
 * or coolant, and fit the machine's travel.
 *
 * This test streams a whole program, which the ordinary real-machine tests deliberately do not. It
 * needs its own opt-in (GRBLPILOT_REAL_AIRRUN=1) and an operator at the machine: no material, no tool
 * in the spindle, hand on the stop, and the head parked with ~40 mm of travel free in +X, +Y and +Z —
 * the work zero is taken where the machine stands, so the traced path runs from there.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Milling;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using Xunit.Abstractions;

namespace GrblPilot.RealMachineTests;

/// <summary>
/// A facing job built the way the console builds it, traced above the stock in the air, and returned to
/// the position it started from.
/// </summary>
public class MillingAirRunRealMachineTests(ITestOutputHelper output)
{
    private static readonly TimeSpan ProgramTimeout = TimeSpan.FromMinutes(3);

    /// <summary>Clearance the traced path keeps above the stock, in millimetres.</summary>
    private const double AirRunHeight = MillingAirRun.DefaultHeight;

    /// <summary>Clearance kept from each end of travel, the same 5 mm the wizard's own check uses.</summary>
    private const double TravelMargin = 5;

    /// <summary>
    /// A 24 × 16 block, one 0.5 mm facing pass with a 6 mm end mill. Small on purpose: an air run is
    /// watched by a person, not timed, and this one covers about a minute of motion. The spindle is
    /// manual (the shipped policy), so no M3/M5 is generated and none may be traced.
    /// </summary>
    [RealMachineAirRunFact]
    public async Task The_consoles_first_facing_job_runs_above_the_stock_and_returns_to_its_start()
    {
        MillingJob job = FacingJob(out MillingAdvice advice);
        var generator = new MillingProgramGenerator();
        MillingProgram program = MillingAirRun.Program(job, generator, AirRunHeight);
        MillingEnvelope box = MillingAirRun.Box(job, AirRunHeight);

        program.IsValid.Should().BeTrue($"the console's own program must be valid, was {program.Error}");
        program.Lines.Should().NotContain(line => AirRunSupport.SpindleOrCoolant(line),
            "an air run leaves the spindle and coolant alone");
        MillingAirRun.Refusals(program, box).Should().BeEmpty(
            "a program outside the cleared box must be refused before it is sent");
        box.MinZ.Should().BeGreaterThanOrEqualTo(AirRunHeight - 0.001,
            "the deepest traced move still runs a full clearance above the stock's top");

        output.WriteLine($"air run: {program.Lines.Count} lines, {program.Passes} passes, " +
                         $"{advice.StepDown:0.##} mm per pass at F{advice.FeedRate:0}, " +
                         $"estimated {program.EstimatedTime.TotalSeconds:0} s");
        output.WriteLine($"box: X {box.MinX:0.###}..{box.MaxX:0.###} · Y {box.MinY:0.###}..{box.MaxY:0.###} · " +
                         $"Z {box.MinZ:0.###}..{box.MaxZ:0.###} (work coordinates)");
        foreach (string line in program.Lines)
            output.WriteLine($"  | {line}");

        var protocol = new GrblProtocol(new NullCommunicationStream());
        var runner = new JobRunner(protocol, new GCodeStreamer(protocol));

        // The controller's own words when it refuses a line: the run ends in Error and this is the
        // only place the reason is written down.
        protocol.ErrorReceived += (_, code) => output.WriteLine($"controller refused a line: error:{code}");
        protocol.MessageReceived += (_, message) => output.WriteLine($"controller: {message}");

        var comms = new CommunicationService(
            [new TelnetStreamConnector(new StreamFactory(), RealMachineEndpoint.StreamType,
                                       RealMachineEndpoint.Port)],
            protocol);

        double originalMode = double.NaN;
        Point6D? previousG54 = null;
        Point6D? startWork = null;

        // The app polls the machine's state the whole time it is connected (StatusPollingService,
        // 250 ms). The run needs those reports: the acknowledgement of a line that is still standing
        // in the planner queue arrives only when the machine reaches it, and the runner tells that
        // apart from a dead link by the state being reported (JobRunner.KeepWaitingWhenLate).
        using var polling = new CancellationTokenSource();
        Task? poll = null;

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

            MillingTravel travel = await ReadTravelAsync(protocol);
            RequireProgramFitsInTravel(box, travel);
            output.WriteLine($"travel: X {travel.X:0.#} · Y {travel.Y:0.#} · Z {travel.Z:0.#} mm " +
                             $"({TravelMargin:0} mm kept at each end)");

            previousG54 = await AirRunSupport.ReadG54Async(protocol);
            originalMode = await AirRunSupport.SetSettingAsync(protocol, AirRunSupport.LatheModeSetting, 0);
            output.WriteLine($"$32: {originalMode:0} -> 0 (mill frame, restored when the run ends)");

            // The program is written in work coordinates, so the zero is taken where the machine stands
            // for the run and put back afterwards. Without it the first rapid would run to whatever the
            // last job left in G54.
            await AirRunSupport.RunProgramAsync(runner, AirRunSupport.WorkZeroBlocks, "air run setup",
                                                ProgramTimeout);
            ControllerState zeroed = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            startWork = zeroed.ComputedWorkPosition;

            output.WriteLine($"work zero: WPos {AirRunSupport.Format(startWork.Value)} " +
                             $"(taken at MPos {AirRunSupport.Format(zeroed.MachinePosition)})");
            AirRunSupport.RequireWorkZero(startWork.Value);

            await protocol.SetRapidOverrideAsync(AirRunSupport.SlowRapidPercent);
            output.WriteLine($"rapid override: {AirRunSupport.SlowRapidPercent}% until the run ends");

            // From here the machine only answers program lines, so the app's own status polling
            // starts now — it is what tells a late acknowledgement apart from a dead link.
            poll = PollStatusAsync(protocol, polling.Token);

            runner.LoadProgram(program.Lines, "milling air run");
            await runner.StartAsync().WaitAsync(ProgramTimeout);
            runner.State.Should().Be(JobState.Completed,
                $"every line must be acknowledged — stopped at line {runner.CurrentLine} of " +
                $"{runner.TotalLines}; an error or an alarm ends the run");

            ControllerState traced = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            output.WriteLine($"after the air run: state {traced.State}, " +
                             $"MPos {AirRunSupport.Format(traced.MachinePosition)} / " +
                             $"WPos {AirRunSupport.Format(traced.ComputedWorkPosition)}");

            runner.LoadProgram(MillingAirRun.ReturnProgram(startWork.Value), "return to start");
            await runner.StartAsync().WaitAsync(ProgramTimeout);
            runner.State.Should().Be(JobState.Completed, "the return program must run to its end");

            ControllerState home = await AirRunSupport.WaitForIdleAsync(protocol, AirRunSupport.IdleTimeout);
            Point6D returned = home.ComputedWorkPosition;

            output.WriteLine($"end: state {home.State}, MPos {AirRunSupport.Format(home.MachinePosition)} / " +
                             $"WPos {AirRunSupport.Format(returned)}");

            returned.X.Should().BeApproximately(startWork.Value.X, AirRunSupport.ReturnToleranceMm,
                "the return is in the work coordinates the start was read in");
            returned.Y.Should().BeApproximately(startWork.Value.Y, AirRunSupport.ReturnToleranceMm);
            returned.Z.Should().BeApproximately(startWork.Value.Z, AirRunSupport.ReturnToleranceMm);

            home.State.Should().Be(ControllerStatus.Idle);
        }
        finally
        {
            await AirRunSupport.RestoreAsync(output, protocol, comms, runner, ProgramTimeout,
                                             originalMode, previousG54, startWork,
                                             MillingAirRun.ReturnProgram);

            polling.Cancel();
            if (poll is not null)
            {
                try { await poll; }
                catch (OperationCanceledException) { }
            }

            await comms.DisconnectAsync();
            protocol.Dispose();
        }
    }

    /// <summary>
    /// Ask for a status report four times a second, as the app's <c>StatusPollingService</c> does —
    /// the reports are what tell a late acknowledgement apart from a link that stopped answering.
    /// </summary>
    private static async Task PollStatusAsync(IControllerProtocol protocol, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await protocol.StatusReportAsync(ct);
                await Task.Delay(TimeSpan.FromMilliseconds(250), ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                // The link went away; the run's own checks report that.
                _ = ex;
                return;
            }
        }
    }

    /// <summary>
    /// The job as the console builds it: the stock the operator answered, the cutter in the spindle, and
    /// the advisor's numbers for the material — accepted, so the job holds exactly what a program is made
    /// from.
    /// </summary>
    private static MillingJob FacingJob(out MillingAdvice advice)
    {
        var tool = new MillingTool { Kind = MillingToolKind.EndMill, Diameter = 6 };
        var parameters = new MillingParameters { Width = 24, Height = 16, Depth = 0.5, ToolDiameter = 6 };

        advice = new MillingAdvisor(new MillingLibrary())
            .Recommend(MillingOperation.Face, MillingMaterial.Aluminium, tool, parameters);

        return new MillingJob { Stock = new MillingStock { Width = 24, Height = 16, Thickness = 20 } }
            .Add(new MillingOperationSpec
            {
                Operation = MillingOperation.Face,
                Parameters = advice.ApplyTo(parameters),
                Tool = tool,
            });
    }

    /// <summary>The controller's travel limits ($130–$132), as the app's own checks read them.</summary>
    private static async Task<MillingTravel> ReadTravelAsync(GrblProtocol protocol)
    {
        IReadOnlyList<ControllerSetting> settings = await protocol.LoadSettingsAsync();

        double Value(int id) => double.Parse(settings.First(s => s.Id == id).Value, NumberStyles.Float,
                                             CultureInfo.InvariantCulture);

        return new MillingTravel
        {
            X = Value(130),
            Y = Value(131),
            Z = Math.Abs(Value(132)),   // grbl's Z travel comes back as a negative reach
        };
    }

    /// <summary>
    /// Refuses the run before a line is sent when the traced path is longer than the machine's own travel.
    /// </summary>
    /// <remarks>
    /// This is the span, not the absolute place: the zero is taken where the machine stands, so the run
    /// starts at the current position and the only thing the test can know without the head's intended
    /// parking spot is that the path fits inside the axis. The margin is kept at each end.
    /// </remarks>
    private static void RequireProgramFitsInTravel(MillingEnvelope box, MillingTravel travel)
    {
        RequireSpan("X", box.MaxX - box.MinX, travel.X);
        RequireSpan("Y", box.MaxY - box.MinY, travel.Y);
        RequireSpan("Z", box.MaxZ - box.MinZ, travel.Z);

        static void RequireSpan(string axis, double needed, double available)
        {
            if (needed > available - 2 * TravelMargin)
                throw new InvalidOperationException(
                    $"The air run needs {needed:0.#} mm of {axis} travel; the machine has {available:0.#} mm " +
                    $"with {TravelMargin:0} mm kept at each end — shrink the job or move the zero.");
        }
    }
}
