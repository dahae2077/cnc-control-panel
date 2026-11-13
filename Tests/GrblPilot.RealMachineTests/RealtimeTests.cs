/*
 * RealtimeTests.cs - part of GrblPilot real-hardware tests
 *
 * The real-time bytes GrblProtocol sends — feed hold, cycle start, jog cancel, soft reset and the
 * overrides — against the real controller. A real-time command is never acknowledged on the wire:
 * the only evidence it was taken is the status report that follows, so every test here asserts on
 * states and percentages the controller reported, not on what was written.
 *
 * Motion stays inside the guarded session's envelope. Feed hold does not stop a jog in grblHAL
 * (state_machine.c ignores it for STATE_JOG), so the stop-a-motion test is jog cancel, and the
 * hold/resume test parks the controller from Idle — the same state transition the job runner relies
 * on. A reset in the middle of a jog is the only way to see ALARM:3 and the unlock that clears it,
 * and it moves the axis a fraction of a millimetre before the stop.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Protocol;
using GrblPilot.Core.Safety;
using GrblPilot.Infrastructure.RealMachine;
using Xunit.Abstractions;

namespace GrblPilot.RealMachineTests;

public class RealtimeTests(ITestOutputHelper output)
{
    private const double JogDistanceMm = 4.0;

    /// <summary>Slow enough (8 s for 4 mm) that a stop lands well before the commanded end.</summary>
    private const double SlowJogFeedRate = 30;

    private const int AlarmAbortCycle = 3;

    private static readonly TimeSpan RealtimeTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ResetTimeout = TimeSpan.FromSeconds(10);

    [RealMachineFact]
    public async Task Feed_hold_is_reported_and_cycle_start_returns_to_idle()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();
        IControllerProtocol controller = session.Controller;

        Point6D before = await session.ReadPositionAsync();

        try
        {
            await controller.FeedHoldAsync();

            ControllerState held = await WaitForStateAsync(controller,
                state => state.State == ControllerStatus.Hold, RealtimeTimeout, "Hold");

            held.IsMotionHeld.Should().BeTrue("Hold is the state the job view shows as paused");
            held.IsMoving.Should().BeFalse();
            output.WriteLine($"hold: {held.State} (feed override {held.FeedOverride}%)");

            ControllerState stillHeld = await ReadStateAsync(controller, RealtimeTimeout);
            stillHeld.State.Should().Be(ControllerStatus.Hold,
                "a hold is held until cycle start; it is not a momentary report");
        }
        finally
        {
            // Leave the controller where the next test can start even if an assertion failed above.
            await controller.CycleStartAsync();
        }

        ControllerState resumed = await WaitForStateAsync(controller,
            state => state.State == ControllerStatus.Idle, RealtimeTimeout, "Idle after cycle start");
        output.WriteLine($"resume: {resumed.State}");

        Point6D after = await session.ReadPositionAsync();
        Distance(before, after).Should().BeLessThanOrEqualTo(RealMachineSession.ReturnToleranceMm,
            "holding and resuming at rest must not move an axis");
    }

    [RealMachineFact]
    public async Task A_jog_reports_live_position_and_jog_cancel_stops_it_before_the_end()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();
        IControllerProtocol controller = session.Controller;

        Point6D start = await session.ReadPositionAsync();
        output.WriteLine($"start: {Format(start)}");

        try
        {
            await controller.JogAsync(new JogCommand('X', JogDistanceMm, SlowJogFeedRate));

            ControllerState jogging = await WaitForStateAsync(controller,
                state => state.State == ControllerStatus.Jog, TimeSpan.FromSeconds(3), "Jog");
            output.WriteLine($"jog: {jogging.State}, MPos {Format(jogging.MachinePosition)}");

            Point6D first = await session.ReadPositionAsync();
            await Task.Delay(500);
            Point6D second = await session.ReadPositionAsync();

            (second.X - start.X).Should().BeGreaterThan(0, "the +X jog must have started to move");
            second.X.Should().BeGreaterThan(first.X,
                "status reports during a jog show the axis where it is now, not where it will end");
            Distance(second, session.Origin!.Value).Should().BeLessThanOrEqualTo(MotionSafetyGuard.EnvelopeMm,
                "the live report must stay inside the guarded envelope");

            // grblHAL ignores feed hold for STATE_JOG (state_machine.c state_hold). A sender that uses
            // hold to stop a jog would watch it keep going; 0x85 is the command that stops it.
            await controller.FeedHoldAsync();
            await Task.Delay(500);
            ControllerState afterHold = await ReadStateAsync(controller, RealtimeTimeout);
            afterHold.State.Should().Be(ControllerStatus.Jog,
                "grblHAL ignores feed hold during a jog; jog cancel is the stop");

            await controller.JogCancelAsync();

            ControllerState stopped = await WaitForStateAsync(controller,
                state => state.State == ControllerStatus.Idle, RealtimeTimeout, "Idle after jog cancel");
            output.WriteLine($"cancel: {stopped.State}, MPos {Format(stopped.MachinePosition)}");

            await Task.Delay(300); // let the deceleration finish before reading the final position
            Point6D end = await session.ReadPositionAsync();
            output.WriteLine($"end: {Format(end)} (commanded end would be X{start.X + JogDistanceMm:0.###})");

            (end.X - start.X).Should().BeGreaterThan(0, "the jog moved before it was cancelled");
            (end.X - start.X).Should().BeLessThan(JogDistanceMm - RealMachineSession.ReturnToleranceMm,
                "jog cancel stopped the axis before the commanded end");
            Distance(end, session.Origin!.Value).Should().BeLessThanOrEqualTo(MotionSafetyGuard.EnvelopeMm);
        }
        finally
        {
            // If an assertion above threw mid-jog, the session must still find an idle machine.
            await controller.JogCancelAsync();
        }

        await session.ReturnToOriginAsync();
    }

    [RealMachineFact]
    public async Task Override_commands_are_reported_back_by_the_controller()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();
        IControllerProtocol controller = session.Controller;

        try
        {
            await NormalizeOverridesAsync(controller);
            output.WriteLine("overrides: 100/100/100 (feed/rapid/spindle)");

            await controller.StepFeedOverrideAsync(10);
            await WaitForOverridesAsync(controller, 110, 100, 100);
            output.WriteLine("feed: +10 -> 110");

            await controller.StepFeedOverrideAsync(-20);
            await WaitForOverridesAsync(controller, 90, 100, 100);
            output.WriteLine("feed: -20 -> 90");

            await controller.StepSpindleOverrideAsync(10);
            await WaitForOverridesAsync(controller, 90, 100, 110);
            output.WriteLine("spindle: +10 -> 110");

            await controller.SetRapidOverrideAsync(50);
            await WaitForOverridesAsync(controller, 90, 50, 110);
            output.WriteLine("rapid: 50");

            await controller.SetRapidOverrideAsync(25);
            await WaitForOverridesAsync(controller, 90, 25, 110);
            output.WriteLine("rapid: 25");
        }
        finally
        {
            await NormalizeOverridesAsync(controller);
        }
    }

    [RealMachineFact]
    public async Task Soft_reset_announces_itself_and_the_link_comes_back_idle()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();
        IControllerProtocol controller = session.Controller;

        Point6D before = await session.ReadPositionAsync();
        int resetAnnouncements = 0;

        void OnReset(object? sender, EventArgs args) => Interlocked.Increment(ref resetAnnouncements);

        controller.ResetReceived += OnReset;
        try
        {
            await controller.SoftResetAsync();

            ControllerState idle = await WaitForStateAsync(controller,
                state => state.State == ControllerStatus.Idle, ResetTimeout, "Idle after soft reset");
            idle.IsAlarmed.Should().BeFalse("a reset from Idle aborts no cycle, so it raises no alarm");
            output.WriteLine($"reset from Idle: {idle.State}");
        }
        finally
        {
            controller.ResetReceived -= OnReset;
        }

        Volatile.Read(ref resetAnnouncements).Should().BeGreaterThan(0,
            "the sender announces its own reset before the banner, so a job stops even if the banner is late");

        Point6D after = await session.ReadPositionAsync();
        Distance(before, after).Should().BeLessThanOrEqualTo(RealMachineSession.ReturnToleranceMm,
            "a soft reset leaves the position where it was");
    }

    [RealMachineFact]
    public async Task A_reset_during_a_jog_raises_alarm_three_and_unlock_restores_idle()
    {
        await using RealMachineSession session = await RealMachineSession.OpenAsync();
        IControllerProtocol controller = session.Controller;
        int alarmCode = -1;

        void OnAlarm(object? sender, int code) => Volatile.Write(ref alarmCode, code);

        controller.AlarmReceived += OnAlarm;
        try
        {
            await controller.JogAsync(new JogCommand('X', JogDistanceMm, SlowJogFeedRate));
            await WaitForStateAsync(controller, state => state.State == ControllerStatus.Jog,
                TimeSpan.FromSeconds(3), "Jog before the reset");
            await Task.Delay(400); // let the axis move a little before the reset kills the cycle

            await controller.SoftResetAsync();

            ControllerState alarmed = await WaitForStateAsync(controller,
                state => state.State == ControllerStatus.Alarm, ResetTimeout, "Alarm after resetting a jog");
            output.WriteLine($"reset during jog: {alarmed.State}:{alarmed.Substate}, " +
                             $"MPos {Format(alarmed.MachinePosition)}");

            alarmed.Substate.Should().Be(AlarmAbortCycle,
                "grblHAL reports ALARM:3 when a reset aborts a cycle");
            Volatile.Read(ref alarmCode).Should().Be(AlarmAbortCycle,
                "ALARM:3 must reach the alarm event the app shows to the operator");
        }
        finally
        {
            // Never leave the controller alarmed for the next test or for the operator.
            await UnlockSafelyAsync(controller);
            controller.AlarmReceived -= OnAlarm;
        }

        ControllerState idle = await WaitForStateAsync(controller,
            state => state.State == ControllerStatus.Idle, RealtimeTimeout, "Idle after $X");
        output.WriteLine($"unlock: {idle.State}, MPos {Format(idle.MachinePosition)}");

        Point6D stopped = await session.ReadPositionAsync();
        Distance(stopped, session.Origin!.Value).Should().BeLessThanOrEqualTo(MotionSafetyGuard.EnvelopeMm,
            "the reset stopped a 4 mm jog, so the axis is still inside the guarded envelope");

        await session.ReturnToOriginAsync();
    }

    /// <summary>Step every override back to 100% so one test cannot tint the next one.</summary>
    private static async Task NormalizeOverridesAsync(IControllerProtocol controller)
    {
        ControllerState state = await ReadStateAsync(controller, RealtimeTimeout);

        await controller.StepFeedOverrideAsync(100 - state.FeedOverride);
        await controller.StepSpindleOverrideAsync(100 - state.SpindleOverride);
        await controller.SetRapidOverrideAsync(100);

        await WaitForOverridesAsync(controller, 100, 100, 100);
    }

    private static async Task WaitForOverridesAsync(IControllerProtocol controller, int feed, int rapid,
                                                     int spindle)
    {
        ControllerState state = await WaitForStateAsync(controller,
            report => report.FeedOverride == feed && report.RapidOverride == rapid &&
                      report.SpindleOverride == spindle,
            RealtimeTimeout,
            $"overrides {feed}/{rapid}/{spindle} (feed/rapid/spindle)");

        state.FeedOverride.Should().Be(feed);
        state.RapidOverride.Should().Be(rapid);
        state.SpindleOverride.Should().Be(spindle);
    }

    /// <summary>Send <c>$X</c> and ignore a failure when the link is already gone.</summary>
    private async Task UnlockSafelyAsync(IControllerProtocol controller)
    {
        try
        {
            await controller.UnlockAsync();
        }
        catch (Exception ex)
        {
            output.WriteLine($"could not unlock the controller: {ex.Message} — clear it at the machine");
        }
    }

    /// <summary>Ask for a status report and wait for the one this request caused.</summary>
    private static async Task<ControllerState> ReadStateAsync(IControllerProtocol controller, TimeSpan timeout) =>
        await TryReadStateAsync(controller, timeout)
        ?? throw new TimeoutException(
            $"The controller did not answer a status report within {timeout.TotalSeconds:0} s.");

    private static async Task<ControllerState?> TryReadStateAsync(IControllerProtocol controller, TimeSpan timeout)
    {
        var tcs = new TaskCompletionSource<ControllerState>(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnState(object? sender, ControllerState state) => tcs.TrySetResult(state);

        controller.StateChanged += OnState;
        try
        {
            await controller.StatusReportAsync();
            return await tcs.Task.WaitAsync(timeout);
        }
        catch (TimeoutException)
        {
            // A controller in the middle of a reset stops answering for a moment; the caller retries.
            return null;
        }
        finally
        {
            controller.StateChanged -= OnState;
        }
    }

    private static async Task<ControllerState> WaitForStateAsync(IControllerProtocol controller,
                                                                 Func<ControllerState, bool> predicate,
                                                                 TimeSpan timeout, string expectation)
    {
        DateTime deadline = DateTime.UtcNow + timeout;
        ControllerState? last = null;

        while (DateTime.UtcNow < deadline)
        {
            if (await TryReadStateAsync(controller, TimeSpan.FromSeconds(2)) is { } state)
            {
                last = state;

                if (predicate(state))
                    return state;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException(
            $"The controller did not report {expectation} within {timeout.TotalSeconds:0} s" +
            (last is null ? "." : $" (last {last.State}:{last.Substate})."));
    }

    private static double Distance(Point6D a, Point6D b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)));

    private static string Format(Point6D point) =>
        FormattableString.Invariant($"X{point.X:0.###} Y{point.Y:0.###} Z{point.Z:0.###}");
}
