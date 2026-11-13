/*
 * AirRunSupport.cs - part of GrblPilot real-hardware tests
 *
 * What both air-run tests do around the program: take the work zero where the machine stands, put
 * the controller in the lathe frame, read a hold, run the return program and put the settings back.
 * It moved out of LatheAirRunRealMachineTests unchanged so the long streaming run and the
 * face-and-turn run share one implementation.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

using System.Globalization;
using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Job;
using GrblPilot.Core.Lathe;
using GrblPilot.Core.Protocol;
using GrblPilot.Core.Safety;
using GrblPilot.Infrastructure;
using Xunit.Abstractions;

namespace GrblPilot.RealMachineTests;

/// <summary>
/// The setup, the reads that make a pause visible, and the restore an air run needs — the same for
/// a program of 18 lines and for one that runs for a minute.
/// </summary>
internal static class AirRunSupport
{
    public const double ReturnToleranceMm = 0.05;
    public const double ZeroToleranceMm = 0.01;
    public const double SettleToleranceMm = 0.001;
    public const int LatheModeSetting = 32;
    public const int SlowRapidPercent = 25;

    public static readonly TimeSpan IdleTimeout = TimeSpan.FromSeconds(60);

    /// <summary>The blocks that take the work zero where the machine stands.</summary>
    public static IReadOnlyList<string> WorkZeroBlocks { get; } = ["G21", "G90", "G54", "G10 L20 P0 X0 Y0 Z0"];

    /// <summary>Run a program through the same runner everything else uses.</summary>
    public static async Task RunProgramAsync(JobRunner runner, IReadOnlyList<string> lines, string name,
                                             TimeSpan timeout)
    {
        runner.LoadProgram(lines, name);
        await runner.StartAsync().WaitAsync(timeout);

        runner.State.Should().Be(JobState.Completed, $"'{name}' must be acknowledged line by line");
    }

    /// <summary>
    /// Wait until the run has acknowledged <paramref name="line"/> lines. Polls the runner only: a
    /// status report asked for at the wrong moment would be read as a hold (see the note in
    /// LongStreamRealMachineTests), and this wait does not need one.
    /// </summary>
    public static async Task WaitForLineAsync(JobRunner runner, int line, TimeSpan timeout)
    {
        DateTime deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            if (runner.CurrentLine >= line)
                return;

            if (runner.State is JobState.Error or JobState.Completed)
                throw new InvalidOperationException(
                    $"The run ended in {runner.State} at line {runner.CurrentLine} of {runner.TotalLines}, " +
                    $"before reaching line {line}.");

            await Task.Delay(20);
        }

        throw new TimeoutException(
            $"The run did not reach line {line} within {timeout.TotalSeconds:0} s " +
            $"(it is at line {runner.CurrentLine} of {runner.TotalLines}, state {runner.State}).");
    }

    /// <summary>
    /// Best effort when a test throws mid-run: stop the motion, then reset the controller so the next
    /// step — and the operator — start from a machine that is not moving.
    /// </summary>
    public static async Task StopActiveRunAsync(ITestOutputHelper output, JobRunner runner, TimeSpan timeout)
    {
        if (runner.State is not (JobState.Running or JobState.Paused or JobState.AwaitingToolChange))
            return;

        try
        {
            if (runner.State == JobState.Running)
                await runner.PauseAsync();

            await runner.StopAsync().WaitAsync(timeout);
        }
        catch (Exception ex)
        {
            output.WriteLine($"could not stop the run: {ex.Message} — stop it at the machine");
        }
    }

    /// <summary>
    /// The one gate the air run may not pass without: the program is in work coordinates, so it is
    /// not sent unless the zero reads 0,0,0. This is the same rule the guarded session enforces
    /// with <see cref="MotionSafetyException"/> before any jog.
    /// </summary>
    public static void RequireWorkZero(Point6D work)
    {
        if (Math.Abs(work.X) > ZeroToleranceMm || Math.Abs(work.Y) > ZeroToleranceMm ||
            Math.Abs(work.Z) > ZeroToleranceMm)
            throw new MotionSafetyException(
                $"The work zero did not take: WPos {Format(work)} is not 0,0,0 — the program was not sent.");
    }

    /// <summary>The G54 offset as it stands, so the run can put it back.</summary>
    public static async Task<Point6D?> ReadG54Async(GrblProtocol protocol)
    {
        IReadOnlyDictionary<string, Point6D> offsets = await protocol.LoadWorkOffsetsAsync();
        return offsets.TryGetValue("G54", out Point6D g54) ? g54 : null;
    }

    /// <summary>Write the lathe-mode setting and answer the value it had before.</summary>
    public static async Task<double> SetLatheModeAsync(GrblProtocol protocol, double value) =>
        await SetSettingAsync(protocol, LatheModeSetting, value);

    /// <summary>Write any controller setting and answer the value it had before.</summary>
    public static async Task<double> SetSettingAsync(GrblProtocol protocol, int id, double value)
    {
        IReadOnlyList<ControllerSetting> settings = await protocol.LoadSettingsAsync();
        ControllerSetting? setting = settings.FirstOrDefault(s => s.Id == id);

        double previous = setting is null
            ? 0
            : double.Parse(setting.Value, NumberStyles.Float, CultureInfo.InvariantCulture);

        await protocol.SaveSettingAsync(id, value);

        IReadOnlyList<ControllerSetting> after = await protocol.LoadSettingsAsync();
        double written = double.Parse(after.First(s => s.Id == id).Value,
                                      NumberStyles.Float, CultureInfo.InvariantCulture);
        written.Should().Be(value, $"the controller must take ${id}={value:0}");

        return previous;
    }

    /// <summary>G7 is the program's frame; a controller that refuses it must not be sent the program.</summary>
    public static async Task RequireDiameterModeAsync(GrblProtocol protocol)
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
    public static async Task RestoreAsync(ITestOutputHelper output, GrblProtocol protocol,
                                          ICommunicationService comms, JobRunner runner, TimeSpan timeout,
                                          double originalLatheMode, Point6D? previousG54, Point6D? startWork,
                                          Func<Point6D, IReadOnlyList<string>>? returnProgram = null)
    {
        try
        {
            if (commsOpen() && startWork is { } start)
            {
                ControllerState state = await WaitForIdleAsync(protocol, TimeSpan.FromSeconds(10));
                if (state.State == ControllerStatus.Idle)
                    await RunProgramAsync(runner, (returnProgram ?? LatheAirRun.ReturnProgram)(start),
                                          "return to start (finally)", timeout);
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
    public static async Task<ControllerState> ReadStateAsync(IControllerProtocol protocol, TimeSpan timeout)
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
    public static async Task<ControllerState> WaitForIdleAsync(IControllerProtocol protocol, TimeSpan timeout)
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

    /// <summary>
    /// Poll until a feed hold has stopped the axes: <c>Hold:0</c> (not the decelerating
    /// <c>Hold:1</c>) and two reports in the same place.
    /// </summary>
    public static async Task<ControllerState> WaitForHoldAsync(IControllerProtocol protocol, TimeSpan timeout)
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

            if (last.State == ControllerStatus.Hold && last.Substate == 0)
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
            $"The machine did not come to a hold within {timeout.TotalSeconds:0} s (last state {last.State}).");
    }

    public static double Distance(Point6D a, Point6D b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)));

    public static string Format(Point6D p) =>
        FormattableString.Invariant($"X{p.X:0.###} Y{p.Y:0.###} Z{p.Z:0.###}");

    /// <summary>M3/M4/M7/M8 — anything that switches something on. M30 ends the program and is fine.</summary>
    public static bool SpindleOrCoolant(string line)
    {
        string block = line.TrimStart();

        if (!block.StartsWith('M'))
            return false;

        int end = 1;
        while (end < block.Length && char.IsDigit(block[end]))
            end++;

        return block[1..end] is "3" or "4" or "7" or "8";
    }
}
