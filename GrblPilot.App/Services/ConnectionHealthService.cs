using GrblPilot.Core.Communication;
using GrblPilot.Core.Diagnostics;
using GrblPilot.Core.Job;
using GrblPilot.Core.Protocol;
using GrblPilot.Infrastructure;
using Microsoft.Extensions.Hosting;

namespace GrblPilot.App.Services;

/// <summary>
/// Coordinates PC sleep prevention, Half-Open heartbeat timeout detection, safe disconnect cleanup,
/// Idle auto-reconnect, Run disconnect safety alerts, timestamped logging, and repeated-disconnect
/// Windows NIC / EEE guidance.
/// </summary>
public sealed class ConnectionHealthService : BackgroundService, IConnectionHealthMonitor
{
    public const string PowerSavingGuidanceText =
        "Windows 랜 카드 전원 관리 / EEE 절전 해제 확인";

    private readonly ICommunicationService _comms;
    private readonly IControllerProtocol _controller;
    private readonly ISleepPreventionService _sleepPrevention;
    private readonly IJobRunner? _jobRunner;
    private readonly ILinkWatchdog? _watchdog;
    private readonly IDiagnosticsService? _diagnostics;
    private readonly ConnectionHealthOptions _options;
    private readonly Func<DateTimeOffset> _clock;
    private readonly object _stateLock = new();

    private readonly List<DateTimeOffset> _disconnectTimestamps = [];
    private long _lastInboundTicks;
    private bool _isConnected;
    private bool _intentionalDisconnect;
    private ControllerStatus _lastControllerStatus = ControllerStatus.Unknown;
    private CancellationTokenSource? _reconnectCts;
    private ConnectionHealthSnapshot _current = ConnectionHealthSnapshot.Normal;

    public ConnectionHealthService(
        ICommunicationService comms,
        IControllerProtocol controller,
        ISleepPreventionService sleepPrevention,
        ConnectionHealthOptions? options = null,
        IJobRunner? jobRunner = null,
        ILinkWatchdog? watchdog = null,
        IDiagnosticsService? diagnostics = null,
        Func<DateTimeOffset>? clock = null)
    {
        _comms = comms ?? throw new ArgumentNullException(nameof(comms));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _sleepPrevention = sleepPrevention ?? throw new ArgumentNullException(nameof(sleepPrevention));
        _options = options ?? new ConnectionHealthOptions();
        _jobRunner = jobRunner;
        _watchdog = watchdog;
        _diagnostics = diagnostics;
        _clock = clock ?? (() => DateTimeOffset.Now);

        _isConnected = _comms.ActiveStream?.IsOpen == true;
        _lastInboundTicks = Environment.TickCount64;
        if (_isConnected)
            _sleepPrevention.SetPreventSleep(true);

        _comms.Connected += OnConnected;
        _comms.Disconnected += OnDisconnected;
        _comms.ConnectionLost += OnConnectionLost;

        _controller.StateChanged += OnStateChanged;
        _controller.ResponseReceived += OnTrafficReceived;
        _controller.MessageReceived += OnTrafficReceived;
    }

    /// <inheritdoc />
    public ConnectionHealthSnapshot Current
    {
        get { lock (_stateLock) return _current; }
    }

    /// <inheritdoc />
    public event EventHandler<ConnectionHealthSnapshot>? StatusChanged;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        TimeSpan checkInterval = TimeSpan.FromMilliseconds(Math.Max(100, _options.CheckIntervalMs));
        TimeSpan timeout = TimeSpan.FromSeconds(Math.Max(3, _options.TimeoutSeconds));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(checkInterval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (stoppingToken.IsCancellationRequested)
                return;

            bool shouldReportTimeout = false;
            long silentMs = 0;
            lock (_stateLock)
            {
                if (_isConnected && _comms.ActiveStream?.IsOpen == true)
                {
                    silentMs = Environment.TickCount64 - _lastInboundTicks;
                    if (silentMs >= timeout.TotalMilliseconds)
                    {
                        shouldReportTimeout = true;
                        _isConnected = false;
                    }
                }
            }

            if (shouldReportTimeout)
            {
                string reason = $"Heartbeat timeout: no response from controller for {silentMs / 1000.0:F1} s (Half-Open suspected).";
                LogWarning($"[Link] {reason}");
                await _comms.ReportConnectionLostAsync(reason).ConfigureAwait(false);
            }
        }
    }

    /// <inheritdoc />
    public async Task<bool> ReconnectNowAsync(CancellationToken ct = default)
    {
        CancelPendingReconnect();

        StreamType? type = _comms.LastStreamType;
        string? endpoint = _comms.LastConnectionString;
        if (type is null || string.IsNullOrWhiteSpace(endpoint))
            return false;

        LogTrace($"[Link] Manual reconnect requested -> {type} {endpoint}");
        UpdateSnapshot(Current with
        {
            HasAlert = true,
            IsReconnecting = true,
            CanReconnect = false,
            Message = $"재연결 시도 중... ({endpoint})",
        });

        try
        {
            await _comms.ConnectAsync(type.Value, endpoint, ct).ConfigureAwait(false);
            if (_comms.ActiveStream?.IsOpen == true)
            {
                await _controller.StatusReportAsync(ct).ConfigureAwait(false);
                LogTrace($"[Link] Manual reconnect succeeded -> {type} {endpoint}; requested status sync (?).");
                return true;
            }

            string err = _comms.LastError ?? "stream not open";
            LogWarning($"[Link] Manual reconnect failed -> {type} {endpoint} ({err})");
            UpdateSnapshot(Current with
            {
                HasAlert = true,
                IsReconnecting = false,
                CanReconnect = true,
                Message = $"재연결 실패: {err}",
            });
            return false;
        }
        catch (Exception ex)
        {
            LogWarning($"[Link] Manual reconnect exception -> {ex.Message}");
            UpdateSnapshot(Current with
            {
                HasAlert = true,
                IsReconnecting = false,
                CanReconnect = true,
                Message = $"재연결 실패: {ex.Message}",
            });
            return false;
        }
    }

    /// <inheritdoc />
    public void DismissAlert()
    {
        UpdateSnapshot(ConnectionHealthSnapshot.Normal);
    }

    private void OnConnected(object? sender, EventArgs e)
    {
        CancelPendingReconnect();

        bool showGuidance;
        int recentCount;
        lock (_stateLock)
        {
            _isConnected = true;
            _intentionalDisconnect = false;
            _lastInboundTicks = Environment.TickCount64;
            PruneOldDisconnectsLocked();
            recentCount = _disconnectTimestamps.Count;
            showGuidance = recentCount >= Math.Max(1, _options.RepeatedDisconnectThreshold);
        }

        _sleepPrevention.SetPreventSleep(true);
        LogTrace($"[Link] Connected to {_comms.LastStreamType} {_comms.LastConnectionString}.");

        // Keep the NIC power-saving guidance visible even after reconnect if disconnects have repeated.
        if (showGuidance)
        {
            UpdateSnapshot(new ConnectionHealthSnapshot
            {
                HasAlert = true,
                IsRunDisconnect = false,
                IsReconnecting = false,
                ShowPowerSavingGuidance = true,
                RecentDisconnectCount = recentCount,
                CanReconnect = false,
                Message = $"반복 연결 끊김이 감지되었습니다 ({recentCount}회). 현재는 다시 연결되었습니다.",
                GuidanceMessage = PowerSavingGuidanceText,
            });
        }
        else
        {
            UpdateSnapshot(ConnectionHealthSnapshot.Normal);
        }
    }

    private void OnDisconnected(object? sender, EventArgs e)
    {
        lock (_stateLock)
        {
            _isConnected = false;
            _lastControllerStatus = ControllerStatus.Unknown;
        }

        _sleepPrevention.SetPreventSleep(false);
    }

    private void OnConnectionLost(object? sender, string reason)
    {
        bool wasActive;
        int recentCount;
        bool showGuidance;

        lock (_stateLock)
        {
            _isConnected = false;
            wasActive = _lastControllerStatus is ControllerStatus.Run or ControllerStatus.Jog or ControllerStatus.Home
                        || _jobRunner?.State is JobState.Running or JobState.Paused or JobState.AwaitingToolChange;
            _lastControllerStatus = ControllerStatus.Unknown;

            _disconnectTimestamps.Add(_clock());
            PruneOldDisconnectsLocked();
            recentCount = _disconnectTimestamps.Count;
            showGuidance = recentCount >= Math.Max(1, _options.RepeatedDisconnectThreshold);
        }

        _sleepPrevention.SetPreventSleep(false);

        if (_watchdog is LinkWatchdog concreteWatchdog && wasActive)
            concreteWatchdog.ForceLinkLost();

        LogError($"[Link] Connection lost (wasActive={wasActive}, recentCount={recentCount}): {reason}");

        bool hasEndpoint = _comms.LastStreamType is not null && !string.IsNullOrWhiteSpace(_comms.LastConnectionString);

        if (wasActive)
        {
            // Safety rule: NEVER auto-retransmit or auto-resume after a disconnect during active motion/job.
            CancelPendingReconnect();
            UpdateSnapshot(new ConnectionHealthSnapshot
            {
                HasAlert = true,
                IsRunDisconnect = true,
                IsReconnecting = false,
                ShowPowerSavingGuidance = showGuidance,
                RecentDisconnectCount = recentCount,
                CanReconnect = hasEndpoint,
                Message = $"가공/구동 중 연결이 끊어졌습니다 ({reason}). 자동 재전송을 중단했습니다. 기계 상태를 확인한 뒤 재연결하세요.",
                GuidanceMessage = showGuidance ? PowerSavingGuidanceText : string.Empty,
            });
            return;
        }

        UpdateSnapshot(new ConnectionHealthSnapshot
        {
            HasAlert = true,
            IsRunDisconnect = false,
            IsReconnecting = _options.AutoReconnectOnIdle && hasEndpoint,
            ShowPowerSavingGuidance = showGuidance,
            RecentDisconnectCount = recentCount,
            CanReconnect = hasEndpoint,
            Message = _options.AutoReconnectOnIdle && hasEndpoint
                ? $"연결이 끊어졌습니다 ({reason}). 대기 상태이므로 자동 재연결을 시도합니다..."
                : $"연결이 끊어졌습니다 ({reason}).",
            GuidanceMessage = showGuidance ? PowerSavingGuidanceText : string.Empty,
        });

        if (_options.AutoReconnectOnIdle && hasEndpoint)
            StartIdleAutoReconnect(reason, showGuidance, recentCount);
    }

    private void StartIdleAutoReconnect(string reason, bool showGuidance, int recentCount)
    {
        CancelPendingReconnect();

        var cts = new CancellationTokenSource();
        lock (_stateLock)
        {
            _reconnectCts = cts;
        }

        _ = Task.Run(() => RunIdleAutoReconnectLoopAsync(reason, showGuidance, recentCount, cts.Token), cts.Token);
    }

    private async Task RunIdleAutoReconnectLoopAsync(
        string originalReason,
        bool showGuidance,
        int recentCount,
        CancellationToken ct)
    {
        StreamType? type = _comms.LastStreamType;
        string? endpoint = _comms.LastConnectionString;
        if (type is null || string.IsNullOrWhiteSpace(endpoint))
            return;

        int maxAttempts = Math.Max(1, _options.MaxAutoReconnectAttempts);
        int baseDelayMs = Math.Max(200, _options.ReconnectBaseDelayMs);

        for (int attempt = 1; attempt <= maxAttempts; attempt++)
        {
            int delayMs = baseDelayMs * (1 << (attempt - 1));
            try
            {
                await Task.Delay(delayMs, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            if (ct.IsCancellationRequested || _intentionalDisconnect || _comms.ActiveStream?.IsOpen == true)
                return;

            LogTrace($"[Link] Auto-reconnect attempt {attempt}/{maxAttempts} -> {type} {endpoint}");
            UpdateSnapshot(new ConnectionHealthSnapshot
            {
                HasAlert = true,
                IsRunDisconnect = false,
                IsReconnecting = true,
                ShowPowerSavingGuidance = showGuidance,
                RecentDisconnectCount = recentCount,
                CanReconnect = false,
                Message = $"자동 재연결 시도 중 ({attempt}/{maxAttempts}) -> {endpoint}",
                GuidanceMessage = showGuidance ? PowerSavingGuidanceText : string.Empty,
            });

            try
            {
                await _comms.ConnectAsync(type.Value, endpoint, ct).ConfigureAwait(false);
                if (_comms.ActiveStream?.IsOpen == true)
                {
                    await _controller.StatusReportAsync(ct).ConfigureAwait(false);
                    LogTrace($"[Link] Auto-reconnect succeeded on attempt {attempt}/{maxAttempts} -> {type} {endpoint}; status sync (?) sent.");
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                LogWarning($"[Link] Auto-reconnect attempt {attempt}/{maxAttempts} error: {ex.Message}");
            }
        }

        LogWarning($"[Link] Auto-reconnect exhausted ({maxAttempts} attempts) after: {originalReason}");
        UpdateSnapshot(new ConnectionHealthSnapshot
        {
            HasAlert = true,
            IsRunDisconnect = false,
            IsReconnecting = false,
            ShowPowerSavingGuidance = showGuidance,
            RecentDisconnectCount = recentCount,
            CanReconnect = true,
            Message = $"자동 재연결에 실패했습니다 ({maxAttempts}회 시도). 네트워크 연결을 확인한 뒤 다시 연결하세요.",
            GuidanceMessage = showGuidance ? PowerSavingGuidanceText : string.Empty,
        });
    }

    private void CancelPendingReconnect()
    {
        CancellationTokenSource? cts;
        lock (_stateLock)
        {
            cts = _reconnectCts;
            _reconnectCts = null;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Reconnect loop already completed and disposed this CTS.
            }
        }
    }

    private void OnStateChanged(object? sender, ControllerState report)
    {
        lock (_stateLock)
        {
            _lastInboundTicks = Environment.TickCount64;
            _lastControllerStatus = report.State;
        }
    }

    private void OnTrafficReceived(object? sender, string _)
    {
        lock (_stateLock)
            _lastInboundTicks = Environment.TickCount64;
    }

    private void PruneOldDisconnectsLocked()
    {
        DateTimeOffset cutoff = _clock().AddMinutes(-Math.Max(1, _options.RepeatedDisconnectWindowMinutes));
        _disconnectTimestamps.RemoveAll(ts => ts < cutoff);
    }

    private void UpdateSnapshot(ConnectionHealthSnapshot snapshot)
    {
        lock (_stateLock)
            _current = snapshot;

        StatusChanged?.Invoke(this, snapshot);
    }

    private string Stamp(string message) => $"[{_clock():yyyy-MM-dd HH:mm:ss}] {message}";

    private void LogTrace(string message) => _diagnostics?.LogTrace(Stamp(message));
    private void LogWarning(string message) => _diagnostics?.LogWarning(Stamp(message));
    private void LogError(string message) => _diagnostics?.LogWarning(Stamp(message));

    public override void Dispose()
    {
        CancelPendingReconnect();
        _comms.Connected -= OnConnected;
        _comms.Disconnected -= OnDisconnected;
        _comms.ConnectionLost -= OnConnectionLost;
        _controller.StateChanged -= OnStateChanged;
        _controller.ResponseReceived -= OnTrafficReceived;
        _controller.MessageReceived -= OnTrafficReceived;
        _sleepPrevention.SetPreventSleep(false);
        base.Dispose();
    }
}
