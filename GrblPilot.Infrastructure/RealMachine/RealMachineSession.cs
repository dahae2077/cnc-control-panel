/*
 * RealMachineSession.cs - part of ioSender Infrastructure library
 *
 * The connection process for the one physical grblHAL machine at RealMachineEndpoint, plus the
 * only motion entry point real-hardware tests may use: a guarded jog that stays inside ±5 mm of
 * where the session started and puts the machine back there when it ends.
 *
 * v0.01 / 2026-11-13 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Communication;
using GrblPilot.Core.GCode.Data;
using GrblPilot.Core.Grbl;
using GrblPilot.Core.Protocol;
using GrblPilot.Core.Safety;

namespace GrblPilot.Infrastructure.RealMachine;

/// <summary>
/// An open, guarded session against the real machine. Create it with <see cref="ConnectAsync"/>:
/// that opens the fixed TCP link, identifies the controller, requires it to be idle and arms the
/// motion guard at the current position.
/// </summary>
/// <remarks>
/// <para>
/// The session deliberately offers no homing, reset, unlock, program streaming or raw GCode: those
/// all move the machine outside the guard's reach. A test that needs one of them is a test that
/// must be run by hand, not by the suite.
/// </para>
/// <para>
/// Disposal always tries to put the machine back at the origin first. A return that fails throws,
/// because a swallowed failure is exactly how repeated runs would walk the machine off its mark.
/// </para>
/// </remarks>
public sealed class RealMachineSession : IAsyncDisposable
{
    /// <summary>How close to the origin counts as "back home", in mm.</summary>
    public const double ReturnToleranceMm = 0.05;

    /// <summary>How close to zero the work position has to read after the zero block, in mm.</summary>
    public const double WorkZeroToleranceMm = 0.05;

    /// <summary>Feed used for every test move, in mm/min. Slow enough to watch, fast enough to finish.</summary>
    public const double JogFeedRate = 300;

    private static readonly TimeSpan MotionTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);
    private const double SettleToleranceMm = 0.001;

    private readonly ICommunicationService _comms;
    private readonly IControllerProtocol _controller;
    private readonly IMotionSafetyGuard _guard;

    private ControllerState? _lastState;
    private long _stateVersion;

    /// <summary>The G54 offset before the test took the work zero, so the run can put it back.</summary>
    private Point6D? _previousG54;

    public RealMachineSession(ICommunicationService comms, IControllerProtocol controller,
                              IMotionSafetyGuard guard)
    {
        _comms = comms ?? throw new ArgumentNullException(nameof(comms));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _guard = guard ?? throw new ArgumentNullException(nameof(guard));

        _controller.StateChanged += OnStateChanged;
    }

    /// <summary>What the controller answered to <c>$I+</c>; null until <see cref="ConnectAsync"/> ran.</summary>
    public ControllerIdentity? Identity { get; private set; }

    /// <summary>The most recent status report.</summary>
    public ControllerState? LastState => _lastState;

    /// <summary>The position the session armed the guard with.</summary>
    public Point6D? Origin => _guard.Origin;

    /// <summary>True once the link is open and the guard is armed.</summary>
    public bool IsConnected => _comms.ActiveStream?.IsOpen == true;

    /// <summary>The work position the run took as zero, or null before it was taken.</summary>
    public Point6D? WorkZero { get; private set; }

    /// <summary>
    /// The guarded protocol the session was built on, for tests that exercise real-time commands
    /// (feed hold, cycle start, jog cancel, reset, overrides). It is not a way around the guard: the
    /// same instance refuses raw motion lines and checks every jog, and <see cref="DisposeAsync"/>
    /// still returns the machine to the origin.
    /// </summary>
    internal IControllerProtocol Controller => _controller;

    /// <summary>
    /// Open the fixed <see cref="RealMachineEndpoint"/> link, identify the controller, require
    /// <see cref="ControllerStatus.Idle"/> and arm the motion guard where the machine stands.
    /// </summary>
    public async Task<ControllerState> ConnectAsync(CancellationToken ct = default)
    {
        await _comms.ConnectAsync(RealMachineEndpoint.StreamType, RealMachineEndpoint.ConnectionString, ct)
                   .ConfigureAwait(false);

        if (!IsConnected)
            throw new InvalidOperationException(
                $"Cannot open {RealMachineEndpoint.ConnectionString}: {_comms.LastError ?? "no answer"}.");

        Identity = await _controller.GetIdentityAsync(ct).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                "The machine did not answer $I+; refusing to run motion tests against an unidentified controller.");

        ControllerState state = await WaitForStateAsync(
            s => s.State != ControllerStatus.Unknown, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);

        RequireIdle(state);

        _guard.Arm(ReportedPosition(state));

        // Every real-machine test starts from a G-code work zero taken where the machine stands:
        // the tests then read, move and verify in the same small frame, and a test never begins from
        // whatever offset the last job left in G54.
        await SetWorkZeroAsync(ct).ConfigureAwait(false);

        return state;
    }

    /// <summary>
    /// Take the machine's current position as the work zero with a G-code block
    /// (<c>G54</c> + <c>G10 L20 P0 X0 Y0 Z0</c>). Nothing moves: only the offset changes, so the
    /// guarded ±5 mm envelope is untouched. The previous G54 offset is kept and put back on dispose.
    /// </summary>
    public async Task<Point6D> SetWorkZeroAsync(CancellationToken ct = default)
    {
        EnsureArmed();

        ControllerState state = await WaitForStateAsync(
            _ => true, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

        if (!state.IsMachinePosition)
            throw new MotionSafetyException(
                "The controller reports work positions only; a work zero needs machine coordinates.");

        IReadOnlyDictionary<string, Point6D> offsets =
            await _controller.LoadWorkOffsetsAsync(ct).ConfigureAwait(false);
        _previousG54 = offsets.TryGetValue("G54", out Point6D g54) ? g54 : null;

        await SendAsync("G54", ct).ConfigureAwait(false);
        await SendAsync("G10 L20 P0 X0 Y0 Z0", ct).ConfigureAwait(false);

        ControllerState zeroed = await WaitForStateAsync(
            _ => true, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
        Point6D work = zeroed.ComputedWorkPosition;

        if (Math.Abs(work.X) > WorkZeroToleranceMm || Math.Abs(work.Y) > WorkZeroToleranceMm ||
            Math.Abs(work.Z) > WorkZeroToleranceMm)
            throw new MotionSafetyException(
                $"The work zero did not take: WPos {Describe(work)} is not 0,0,0.");

        WorkZero = work;
        _guard.MarkWorkZero(work);
        return work;
    }

    /// <summary>Ask the controller where it is, in the frame it reports (machine coordinates when available).</summary>
    public async Task<Point6D> ReadPositionAsync(CancellationToken ct = default)
    {
        ControllerState state = await WaitForStateAsync(
            _ => true, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);

        return ReportedPosition(state);
    }

    /// <summary>
    /// A checked jog on X/Y/Z. The guard runs before anything is sent, so a refused move leaves the
    /// machine untouched; a completed move is read back and recorded against the envelope.
    /// </summary>
    public async Task JogAsync(char axis, double distanceMm, CancellationToken ct = default)
    {
        EnsureArmed();

        var command = new JogCommand(axis, distanceMm, JogFeedRate);
        _guard.EnsureAllowed(command);

        await _controller.JogAsync(command, ct).ConfigureAwait(false);
        await WaitForMotionToFinishAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Put every axis back at the origin, then verify it. This is what disposal calls; a test may
    /// also call it explicitly between moves. Each axis is returned separately so one axis that is
    /// already home does not stop the others.
    /// </summary>
    public async Task ReturnToOriginAsync(CancellationToken ct = default)
    {
        EnsureArmed();

        Point6D origin = _guard.Origin!.Value;
        Point6D current = await ReadPositionAsync(ct).ConfigureAwait(false);

        for (int i = 0; i < 3; i++)
        {
            double delta = origin[i] - current[i];

            if (Math.Abs(delta) > ReturnToleranceMm)
                await JogAsync("XYZ"[i], delta, ct).ConfigureAwait(false);
        }

        await VerifyAtOriginAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Read the position back and throw when any of X/Y/Z is farther than the tolerance.</summary>
    public async Task VerifyAtOriginAsync(CancellationToken ct = default)
    {
        EnsureArmed();

        Point6D origin = _guard.Origin!.Value;
        Point6D current = await ReadPositionAsync(ct).ConfigureAwait(false);

        for (int i = 0; i < 3; i++)
        {
            if (Math.Abs(current[i] - origin[i]) > ReturnToleranceMm)
                throw new MotionSafetyException(
                    $"Axis {"XYZ"[i]} is {Math.Abs(current[i] - origin[i]):F3} mm from the origin " +
                    $"(limit {ReturnToleranceMm:F2} mm). The machine is not where the test started.");
        }

        // The return is physical; this is the same place read in the work frame the run zeroed.
        if (_guard.IsWorkZeroSet)
        {
            ControllerState state = await WaitForStateAsync(
                _ => true, TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            Point6D work = state.ComputedWorkPosition;

            if (Math.Abs(work.X) > WorkZeroToleranceMm || Math.Abs(work.Y) > WorkZeroToleranceMm ||
                Math.Abs(work.Z) > WorkZeroToleranceMm)
                throw new MotionSafetyException(
                    $"The machine is not at the work zero: WPos {Describe(work)}.");
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Exception? returnFailure = null;

        if (IsConnected && _guard.IsArmed && _guard.IsWorkZeroSet)
        {
            try
            {
                // The state subscription must still be live here: the return trip reads status
                // reports, and unsubscribing first would make this wait time out (measured).
                await ReturnToOriginAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                returnFailure = ex;
            }
        }

        _controller.StateChanged -= OnStateChanged;
        _guard.Disarm();

        // The zero was only for this test: put the operator's G54 offset back. The guard is gone by
        // now (G10 L2 would be refused while armed) and nothing here moves an axis.
        Exception? offsetFailure = null;
        if (IsConnected && _previousG54 is { } g54)
        {
            try
            {
                await _controller.SaveWorkOffsetAsync("G54", g54, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                offsetFailure = ex;
            }
        }

        try
        {
            await _comms.DisconnectAsync().ConfigureAwait(false);
        }
        catch (Exception) when (returnFailure is not null)
        {
            // The return failure is the one worth reporting; the link is gone either way.
        }

        if (returnFailure is not null)
            throw new MotionSafetyException(
                "Could not return the machine to its origin after the test: " + returnFailure.Message);

        if (offsetFailure is not null)
            throw new MotionSafetyException(
                "Could not put the G54 work offset back after the test: " + offsetFailure.Message);
    }

    /// <summary>Send a setup block that moves nothing, and insist the controller took it.</summary>
    private async Task SendAsync(string line, CancellationToken ct)
    {
        string answer = await _controller.SendAndWaitAsync(line, ct).ConfigureAwait(false);

        if (!string.Equals(answer.Trim(), "ok", StringComparison.OrdinalIgnoreCase))
            throw new MotionSafetyException($"The controller refused '{line}': {answer}");
    }

    private static string Describe(Point6D point) =>
        FormattableString.Invariant($"X{point.X:0.###} Y{point.Y:0.###} Z{point.Z:0.###}");

    /// <summary>
    /// Connect the fixed endpoint with a guarded <see cref="GrblProtocol"/>. The protocol itself
    /// refuses out-of-envelope jogs and raw motion lines, so the guard cannot be bypassed by
    /// holding the protocol instead of the session.
    /// </summary>
    public static async Task<RealMachineSession> OpenAsync(CancellationToken ct = default)
    {
        var guard = new MotionSafetyGuard();
        var protocol = new GrblProtocol(new NullCommunicationStream(), motionGuard: guard);
        var connector = new TelnetStreamConnector(new StreamFactory(), RealMachineEndpoint.StreamType,
                                                  RealMachineEndpoint.Port);
        var comms = new CommunicationService([connector], protocol);
        var session = new RealMachineSession(comms, protocol, guard);

        try
        {
            await session.ConnectAsync(ct).ConfigureAwait(false);
            return session;
        }
        catch
        {
            await session.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    private void OnStateChanged(object? sender, ControllerState state)
    {
        _lastState = state;
        Interlocked.Increment(ref _stateVersion);
    }

    private void EnsureArmed()
    {
        if (!IsConnected)
            throw new InvalidOperationException("The real-machine link is not open.");

        if (!_guard.IsArmed)
            throw new MotionSafetyException("The motion guard is not armed; refusing to move.");
    }

    private static void RequireIdle(ControllerState state)
    {
        if (state.State == ControllerStatus.Idle)
            return;

        string hint = state.State == ControllerStatus.Alarm
            ? " Clear the alarm at the machine and run the test again; the suite will not unlock it."
            : " The suite only starts from Idle; stop or release the controller first.";

        throw new InvalidOperationException($"The machine is {state.State}, not Idle.{hint}");
    }

    private static Point6D ReportedPosition(ControllerState state) =>
        state.IsMachinePosition ? state.MachinePosition : state.ComputedWorkPosition;

    private async Task<ControllerState> WaitForStateAsync(Func<ControllerState, bool> predicate,
                                                          TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();

            if (await RefreshStateAsync(ct).ConfigureAwait(false) is { } state && predicate(state))
                return state;
        }

        throw new TimeoutException(
            $"The controller at {RealMachineEndpoint.ConnectionString} did not report the expected state within {timeout.TotalSeconds:F0} s.");
    }

    /// <summary>
    /// Ask for a status report and return the state only when it arrived <em>after</em> the request.
    /// Without the version check a poll can hand back the Idle report from before a jog was sent,
    /// and a motion would be declared finished before it started.
    /// </summary>
    private async Task<ControllerState?> RefreshStateAsync(CancellationToken ct)
    {
        long before = Interlocked.Read(ref _stateVersion);

        await _controller.StatusReportAsync(ct).ConfigureAwait(false);
        await Task.Delay(PollInterval, ct).ConfigureAwait(false);

        return Interlocked.Read(ref _stateVersion) > before ? _lastState : null;
    }

    private async Task WaitForMotionToFinishAsync(CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + MotionTimeout;
        Point6D? previous = null;
        int settled = 0;

        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();

            if (await RefreshStateAsync(ct).ConfigureAwait(false) is not { } state)
                continue;

            Point6D position = ReportedPosition(state);
            bool idle = state.State == ControllerStatus.Idle;
            bool still = previous is { } p && Distance(p, position) <= SettleToleranceMm;

            settled = idle && still ? settled + 1 : 0;
            previous = position;

            if (settled >= 2)
            {
                _guard.RecordPosition(position);
                return;
            }
        }

        throw new TimeoutException(
            $"The machine did not come to rest within {MotionTimeout.TotalSeconds:F0} s; stop it at the machine.");
    }

    private static double Distance(Point6D a, Point6D b) =>
        Math.Max(Math.Abs(a.X - b.X), Math.Max(Math.Abs(a.Y - b.Y), Math.Abs(a.Z - b.Z)));
}
