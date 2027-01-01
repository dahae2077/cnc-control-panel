/*
 * LinkWatchdog.cs - part of ioSender Core library
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

using GrblPilot.Core.Protocol;

namespace GrblPilot.Core.Communication;

/// <inheritdoc />
/// <remarks>
/// Any word from the controller counts as the link being alive: a status report answers the
/// polling, so a held or slow machine keeps the watchdog quiet while a dead link does not. The
/// thresholds are injectable so a test can watch a 40 ms link instead of a 10 s one.
/// </remarks>
public sealed class LinkWatchdog : ILinkWatchdog, IDisposable
{
    private readonly IControllerProtocol _controller;
    private readonly TimeSpan _warnAfter;
    private readonly TimeSpan _failAfter;
    private readonly TimeSpan _tick;
    private readonly object _gate = new();

    private Timer? _timer;
    private long _lastSeenTicks;
    private bool _watching;
    private bool _warned;
    private bool _lost;
    private int _silentSeconds;

    /// <param name="controller">The link whose incoming words keep the watchdog quiet.</param>
    /// <param name="warnAfter">Silence that has to be shown to the operator (default 10 s).</param>
    /// <param name="failAfter">Silence after which the run is given up on (default 60 s).</param>
    /// <param name="tick">How often silence is sampled (default 1 s).</param>
    public LinkWatchdog(IControllerProtocol controller,
                        TimeSpan? warnAfter = null,
                        TimeSpan? failAfter = null,
                        TimeSpan? tick = null)
    {
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _warnAfter = warnAfter ?? TimeSpan.FromSeconds(10);
        _failAfter = failAfter ?? TimeSpan.FromSeconds(60);
        _tick = tick ?? TimeSpan.FromSeconds(1);

        _controller.StateChanged += OnStatusReport;
        _controller.ResponseReceived += OnResponse;
    }

    /// <inheritdoc />
    public int SilentSeconds
    {
        get
        {
            lock (_gate)
                return _silentSeconds;
        }
    }

    /// <inheritdoc />
    public event EventHandler<int>? SilenceChanged;

    /// <inheritdoc />
    public event EventHandler? LinkLost;

    /// <inheritdoc />
    public void Start()
    {
        lock (_gate)
        {
            _watching = true;
            _warned = false;
            _lost = false;
            _silentSeconds = 0;
            _lastSeenTicks = Environment.TickCount64;
        }

        _timer ??= new Timer(OnTick, null, _tick, _tick);
    }

    /// <inheritdoc />
    public void Stop()
    {
        lock (_gate)
        {
            _watching = false;
            _warned = false;
            _lost = false;
            _silentSeconds = 0;
        }

        Timer? timer = _timer;
        _timer = null;
        timer?.Dispose();
    }

    /// <summary>
    /// Immediately raises <see cref="LinkLost"/> when the transport itself reports a hard drop
    /// (EOF, socket reset, or heartbeat timeout), ending an active run without waiting for the
    /// silence timer to expire.
    /// </summary>
    public void ForceLinkLost()
    {
        bool shouldRaise;
        lock (_gate)
        {
            shouldRaise = !_lost;
            _lost = true;
            _watching = false;
        }

        Timer? timer = _timer;
        _timer = null;
        timer?.Dispose();

        if (shouldRaise)
            LinkLost?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Any word from the controller means the link is alive.</summary>
    private void OnStatusReport(object? sender, ControllerState report) => Touch();

    private void OnResponse(object? sender, string response) => Touch();

    private void Touch()
    {
        bool recovered;

        lock (_gate)
        {
            _lastSeenTicks = Environment.TickCount64;
            recovered = _silentSeconds > 0;
            _silentSeconds = 0;
            _warned = false;
        }

        // The operator has to see the warning go away, not just stop growing.
        if (recovered)
            SilenceChanged?.Invoke(this, 0);
    }

    private void OnTick(object? state)
    {
        int seconds;
        bool warn;
        bool lost;

        lock (_gate)
        {
            if (!_watching)
                return;

            long silentMs = Environment.TickCount64 - _lastSeenTicks;
            seconds = (int)Math.Ceiling(silentMs / 1000d);

            warn = !_warned && silentMs >= _warnAfter.TotalMilliseconds;
            lost = !_lost && silentMs >= _failAfter.TotalMilliseconds;

            if (warn)
                _warned = true;

            if (lost)
            {
                _lost = true;
                _watching = false;
            }

            _silentSeconds = seconds;
        }

        if (warn || lost)
            SilenceChanged?.Invoke(this, seconds);

        if (lost)
            LinkLost?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _controller.StateChanged -= OnStatusReport;
        _controller.ResponseReceived -= OnResponse;
        Stop();
    }
}
