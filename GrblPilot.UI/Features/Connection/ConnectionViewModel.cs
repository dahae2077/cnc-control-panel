/*
 * ConnectionViewModel.cs - part of ioSender UI library
 *
 * Communication connect / disconnect ViewModel.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Machine;
using GrblPilot.Infrastructure;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Connection;

/// <summary>
/// Connection dialog state exposed for MVVM bindings.
/// </summary>
public enum ConnectionDialogState
{
    Disconnected,
    Connecting,
    Connected,
}

/// <summary>
/// Connection modes offered by the manual connection dropdown.
/// </summary>
public enum ManualConnectionMode
{
    Serial,
    Tcp,
}

/// <summary>
/// Manages communication connect / disconnect with Grbl controller.
/// </summary>
/// <remarks>
/// The link is described by a single <see cref="ConnectionString"/> — <c>"COM3"</c> for a serial port,
/// <c>"host:port"</c> for telnet / raw TCP, <c>"ws://host:port"</c> for WebSocket — because that is
/// what <see cref="ICommunicationService.ConnectAsync"/> takes and what the debug auto-connect and the
/// UI scenarios set directly. <see cref="Host"/> and <see cref="Port"/> are structured <em>views</em>
/// over that one string so the connection dialog can offer an IP and a port as separate fields without
/// a second source of truth that could drift from it.
/// </remarks>
public partial class ConnectionViewModel : ObservableObject, IClosableDialog
{
    /// <summary>Default interval between background discovery polls while the dialog is open.</summary>
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(3);

    /// <summary>Host offered when a network connection is first selected.</summary>
    private const string DefaultHost = "192.168.1.1";

    /// <summary>Synthetic discovered-list entry representing the bundled firmware simulator.</summary>
    public static readonly DiscoveredController BuiltInSimulatorItem = new(
        Type: DiscoveredController.SimulatorType,
        Ip: "127.0.0.1",
        Mask: string.Empty,
        Gateway: string.Empty,
        Mac: "built-in-simulator",
        Host: "내장 시뮬레이터",
        IsDhcp: false,
        TelnetPort: 0,
        HttpPort: 0,
        WebSocketPort: 0,
        FtpPort: 0);

    private readonly ICommunicationService _commService;
    private readonly IGrblHalDiscoveryService? _discoveryService;
    private readonly ISerialPortService? _serialPortService;
    private readonly IConnectionHealthMonitor? _healthMonitor;
    private readonly INicPowerManagementService? _nicPowerService;
    private readonly ILastConnectionStore? _lastConnectionStore;
    private readonly IFirmwareSimulatorRunner? _simulatorRunner;
    private readonly IMachineState? _machineState;
    private readonly IUiDispatcher _dispatcher;
    private CancellationTokenSource? _pollingCts;
    private Task? _pollingTask;
    private CancellationTokenSource? _portProbeCts;
    private Task? _portProbeTask;
    private bool _hasCompletedInitialDiscovery;
    private bool _isApplyingDiscoveredEndpoint;
    private bool _isDiscoveryPollingDesired;
    private TimeSpan _discoveryPollInterval = DefaultPollInterval;

    /// <inheritdoc />
    public Action? OnClose { get; set; }

    /// <summary>Closes the connection dialog.</summary>
    [RelayCommand]
    private void Close() => OnClose?.Invoke();

    /// <summary>
    /// Baud rates offered by the connection settings dialog. Items are integers so the
    /// combo box can bind the selection straight to <see cref="BaudRate"/>.
    /// </summary>
    public IReadOnlyList<int> BaudRates { get; } = [9600, 38400, 115200, 230400];

    /// <summary>
    /// Stream types offered by the connection settings dialog: Serial and Ethernet (Raw TCP).
    /// </summary>
    public IReadOnlyList<StreamType> StreamTypes { get; } =
        [StreamType.Serial, StreamType.Tcp];

    /// <summary>
    /// Modes offered by the manual connection dropdown.
    /// </summary>
    public IReadOnlyList<ManualConnectionMode> ManualConnectionModes { get; } =
        [ManualConnectionMode.Serial, ManualConnectionMode.Tcp];

    public ConnectionViewModel(
        ICommunicationService commService,
        IGrblHalDiscoveryService? discoveryService = null,
        IUiDispatcher? dispatcher = null,
        IConnectionHealthMonitor? healthMonitor = null,
        INicPowerManagementService? nicPowerService = null,
        ISerialPortService? serialPortService = null,
        ILastConnectionStore? lastConnectionStore = null,
        IFirmwareSimulatorRunner? simulatorRunner = null,
        IMachineState? machineState = null)
    {
        _commService = commService;
        _discoveryService = discoveryService;
        _serialPortService = serialPortService;
        _healthMonitor = healthMonitor;
        _nicPowerService = nicPowerService;
        _lastConnectionStore = lastConnectionStore;
        _simulatorRunner = simulatorRunner;
        _machineState = machineState;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        EnsureSimulatorInDiscoveredList();

        if (_lastConnectionStore?.Load() is { } saved)
            ApplyLastConnection(saved);

        // The service is the source of truth for the link: it raises Connecting when an attempt
        // starts, Connected when a stream opens, and Disconnected when one fails or the operator
        // closes it. Marshal onto the UI thread because CanExecuteChanged (e.g. DisconnectCommand
        // on a MenuItem) is not auto-marshaled by WPF.
        ConnectionState = ResolveConnectionState(commService);
        commService.Connecting += (_, _) => _dispatcher.Post(() => ConnectionState = ConnectionDialogState.Connecting);
        commService.Connected += (_, _) => _dispatcher.Post(() => ConnectionState = ConnectionDialogState.Connected);
        commService.Disconnected += (_, _) =>
        {
            _simulatorRunner?.Stop();
            _dispatcher.Post(() => ConnectionState = ConnectionDialogState.Disconnected);
        };

        if (_healthMonitor is not null)
        {
            ApplyHealthSnapshot(_healthMonitor.Current);
            _healthMonitor.StatusChanged += (_, snapshot) => _dispatcher.Post(() => ApplyHealthSnapshot(snapshot));
        }
    }

    [ObservableProperty]
    private bool _hasLinkAlert;

    [ObservableProperty]
    private bool _isRunDisconnectAlert;

    [ObservableProperty]
    private bool _showPowerSavingGuidance;

    [ObservableProperty]
    private string _linkAlertMessage = string.Empty;

    [ObservableProperty]
    private string _powerSavingGuidanceMessage = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReconnectCommand))]
    private bool _canManualReconnect;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDisableNicPowerSaving))]
    [NotifyCanExecuteChangedFor(nameof(DisableNicPowerSavingCommand))]
    private bool _isDisablingNicPowerSaving;

    public bool CanDisableNicPowerSaving => !IsDisablingNicPowerSaving && _nicPowerService is not null;

    [RelayCommand(CanExecute = nameof(CanDisableNicPowerSaving))]
    private async Task DisableNicPowerSavingAsync(CancellationToken ct)
    {
        if (_nicPowerService is null)
            return;

        IsDisablingNicPowerSaving = true;
        try
        {
            string? targetHost = IsNetwork ? Host : null;
            NicPowerDisableResult result = await _nicPowerService.DisablePowerSavingAsync(targetHost, ct);
            _dispatcher.Post(() =>
            {
                HasLinkAlert = true;
                ShowPowerSavingGuidance = true;
                PowerSavingGuidanceMessage = result.Message;
            });
        }
        finally
        {
            _dispatcher.Post(() => IsDisablingNicPowerSaving = false);
        }
    }

    [RelayCommand(CanExecute = nameof(CanManualReconnect))]
    private async Task ReconnectAsync(CancellationToken ct)
    {
        if (_healthMonitor is null)
            return;

        await _healthMonitor.ReconnectNowAsync(ct);
    }

    [RelayCommand]
    private void DismissLinkAlert()
    {
        _healthMonitor?.DismissAlert();
    }

    private void ApplyHealthSnapshot(ConnectionHealthSnapshot snapshot)
    {
        HasLinkAlert = snapshot.HasAlert;
        IsRunDisconnectAlert = snapshot.IsRunDisconnect;
        ShowPowerSavingGuidance = snapshot.ShowPowerSavingGuidance;
        LinkAlertMessage = snapshot.Message;
        PowerSavingGuidanceMessage = snapshot.GuidanceMessage;
        CanManualReconnect = snapshot.CanReconnect;
    }

    /// <summary>Controllers found by the most recent UDP discovery scan.</summary>
    public ObservableCollection<DiscoveredController> DiscoveredControllers { get; } = [];

    /// <summary>Available serial ports populated when the COM port dropdown is opened.</summary>
    public ObservableCollection<SerialPortOption> AvailablePorts { get; } = [];

    [ObservableProperty]
    private SerialPortOption? _selectedSerialPort;

    [ObservableProperty]
    private DiscoveredController? _selectedDiscoveredController;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDiscover))]
    private bool _isDiscovering;

    [ObservableProperty]
    private bool _isInitialDiscovering;

    [ObservableProperty]
    private string _discoveryStatus = string.Empty;

    /// <summary>Single source of truth for the connection dialog link state.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsConnected))]
    [NotifyPropertyChangedFor(nameof(IsNotConnected))]
    [NotifyPropertyChangedFor(nameof(IsConnecting))]
    [NotifyPropertyChangedFor(nameof(IsDiscoveredListEnabled))]
    [NotifyPropertyChangedFor(nameof(CanConnect))]
    [NotifyPropertyChangedFor(nameof(CanDiscover))]
    [NotifyPropertyChangedFor(nameof(CanConnectSimulator))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    [NotifyCanExecuteChangedFor(nameof(ConnectSimulatorCommand))]
    [NotifyCanExecuteChangedFor(nameof(DisconnectCommand))]
    private ConnectionDialogState _connectionState;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDiscoveredListEnabled))]
    private bool _isManualConnectionExpanded;

    [ObservableProperty]
    private string _portName = "COM1";

    [ObservableProperty]
    private int _baudRate = 115200;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSerial))]
    [NotifyPropertyChangedFor(nameof(IsNetwork))]
    private ManualConnectionMode _manualConnectionMode = ManualConnectionMode.Serial;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSerial))]
    [NotifyPropertyChangedFor(nameof(IsNetwork))]
    private StreamType _streamType = StreamType.Serial;

    private bool _syncingConnectionMode;

    [ObservableProperty]
    private string _connectionString = "COM1";

    [ObservableProperty]
    private string _lastError = string.Empty;

    /// <summary>True when a communication stream is currently open.</summary>
    public bool IsConnected => ConnectionState == ConnectionDialogState.Connected;

    /// <summary>True when a connection attempt is currently in progress.</summary>
    public bool IsConnecting => ConnectionState == ConnectionDialogState.Connecting;

    /// <summary>Inverse of IsConnected for UI bindings that need a "can connect" guard.</summary>
    public bool IsNotConnected => !IsConnected;

    /// <summary>
    /// True when the discovered controller list can be interacted with. Disabled while the manual
    /// connection expander is open so the primary Connect button unambiguously targets manual settings.
    /// </summary>
    public bool IsDiscoveredListEnabled => IsNotConnected && !IsManualConnectionExpanded;

    /// <summary>True when a new connection attempt can be started.</summary>
    public bool CanConnect => ConnectionState == ConnectionDialogState.Disconnected;

    /// <summary>True when a UDP controller scan can be started.</summary>
    public bool CanDiscover => ConnectionState == ConnectionDialogState.Disconnected && !IsDiscovering && _discoveryService is not null;

    /// <summary>True when background UDP discovery polling is currently active (e.g. while the connection dialog is open).</summary>
    public bool IsDiscoveryPollingActive => _isDiscoveryPollingDesired && _pollingTask is not null;

    private static ConnectionDialogState ResolveConnectionState(ICommunicationService commService) =>
        commService.ActiveStream?.IsOpen == true ? ConnectionDialogState.Connected :
        commService.IsConnecting ? ConnectionDialogState.Connecting :
        ConnectionDialogState.Disconnected;

    /// <summary>True when the selected stream is a serial port (the dialog shows port name + baud).</summary>
    public bool IsSerial => StreamType == StreamType.Serial;

    /// <summary>Inverse of <see cref="IsSerial"/>: telnet, raw TCP or WebSocket (host + port are shown).</summary>
    public bool IsNetwork => StreamType != StreamType.Serial;

    /// <summary>
    /// Host / IP of the network link, read and written through <see cref="ConnectionString"/>.
    /// </summary>
    public string Host
    {
        get => SplitEndpoint(ConnectionString).Host;
        set
        {
            ClearDiscoveredSelectionIfManual();
            ConnectionString = ComposeEndpoint(StreamType, value, Port);
        }
    }

    /// <summary>
    /// TCP port of the network link, read and written through <see cref="ConnectionString"/>. Falls back
    /// to the stream type's default port (23 / 8887 / 81) when the string carries none.
    /// </summary>
    public int Port
    {
        get
        {
            int port = SplitEndpoint(ConnectionString).Port;
            return port > 0 ? port : DefaultPort(StreamType);
        }
        set
        {
            ClearDiscoveredSelectionIfManual();
            ConnectionString = ComposeEndpoint(StreamType, Host, value);
        }
    }

    /// <summary>
    /// Starts asynchronous background discovery polling while the connection dialog is open.
    /// Shows the initial centered indicator (<see cref="IsInitialDiscovering"/>) only for the
    /// first scan; subsequent polls update the list silently.
    /// </summary>
    public void StartDiscoveryPolling(TimeSpan? pollInterval = null)
    {
        StopDiscoveryPolling();

        // Resync with the service whenever the dialog opens so the button reflects reality
        // even if a connect/disconnect transitioned before the dialog finished loading.
        ConnectionState = ResolveConnectionState(_commService);

        if (_discoveryService is null || IsConnected)
            return;

        _discoveryPollInterval = pollInterval is { } p && p >= TimeSpan.Zero ? p : DefaultPollInterval;
        _isDiscoveryPollingDesired = true;
        _hasCompletedInitialDiscovery = false;

        if (IsManualConnectionExpanded)
            return;

        BeginDiscoveryLoop();
    }

    private void BeginDiscoveryLoop()
    {
        CancelDiscoveryLoop();

        if (_discoveryService is null || IsConnected || IsManualConnectionExpanded)
            return;

        _pollingCts = new CancellationTokenSource();
        CancellationToken ct = _pollingCts.Token;
        _pollingTask = PollDiscoveryLoopAsync(_discoveryPollInterval, ct);
    }

    private void CancelDiscoveryLoop()
    {
        CancellationTokenSource? cts = _pollingCts;
        _pollingCts = null;
        _pollingTask = null;
        IsInitialDiscovering = false;

        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    /// <summary>
    /// Stops background discovery polling when the connection dialog closes.
    /// </summary>
    public void StopDiscoveryPolling()
    {
        _isDiscoveryPollingDesired = false;
        StopSerialPortProbing();
        CancelDiscoveryLoop();
    }

    /// <summary>
    /// Refreshes the list of currently available serial ports and probes each port in the
    /// background for a GrblHAL <c>$300</c> controller name.
    /// </summary>
    [RelayCommand]
    public void RefreshSerialPorts()
    {
        StopSerialPortProbing();

        IReadOnlyList<string> portNames = _serialPortService?.GetAvailablePortNames() ?? [];

        string currentPort = PortName;
        AvailablePorts.Clear();

        SerialPortOption? match = null;
        foreach (string name in portNames)
        {
            var option = new SerialPortOption(name);
            AvailablePorts.Add(option);
            if (match is null && name.Equals(currentPort, StringComparison.OrdinalIgnoreCase))
                match = option;
        }

        if (match is not null)
        {
            SelectedSerialPort = match;
        }
        else if (AvailablePorts.Count > 0)
        {
            SelectedSerialPort = AvailablePorts[0];
        }
        else
        {
            SelectedSerialPort = null;
        }

        if (_serialPortService is null || IsConnected || portNames.Count == 0)
            return;

        _portProbeCts = new CancellationTokenSource();
        CancellationToken ct = _portProbeCts.Token;
        int baudRate = BaudRate;
        _portProbeTask = ProbeSerialControllerNamesAsync(portNames, baudRate, ct);
    }

    private void StopSerialPortProbing()
    {
        CancellationTokenSource? cts = _portProbeCts;
        _portProbeCts = null;
        _portProbeTask = null;

        if (cts is not null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    private async Task ProbeSerialControllerNamesAsync(
        IReadOnlyList<string> portNames,
        int baudRate,
        CancellationToken ct)
    {
        if (_serialPortService is null)
            return;

        Task[] tasks = portNames.Select(async portName =>
        {
            string? controllerName;
            try
            {
                controllerName = await _serialPortService
                    .TryReadControllerNameAsync(portName, baudRate, ct)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                return;
            }

            if (ct.IsCancellationRequested || string.IsNullOrWhiteSpace(controllerName))
                return;

            _dispatcher.Post(() =>
            {
                if (ct.IsCancellationRequested)
                    return;

                for (int i = 0; i < AvailablePorts.Count; i++)
                {
                    if (!AvailablePorts[i].PortName.Equals(portName, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var updated = new SerialPortOption(AvailablePorts[i].PortName, controllerName);
                    bool wasSelected = SelectedSerialPort?.PortName.Equals(portName, StringComparison.OrdinalIgnoreCase) == true;
                    AvailablePorts[i] = updated;
                    if (wasSelected)
                        SelectedSerialPort = updated;
                    break;
                }
            });
        }).ToArray();

        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Cancelled when the dropdown reopened, closed, or Connect was pressed.
        }
    }

    private async Task PollDiscoveryLoopAsync(TimeSpan interval, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested && IsNotConnected)
            {
                await RunDiscoveryAsync(isPoll: true, ct);

                if (ct.IsCancellationRequested || IsConnected)
                    break;

                if (interval > TimeSpan.Zero)
                    await Task.Delay(interval, ct);
            }
        }
        catch (OperationCanceledException)
        {
            // Dialog closed or polling restarted.
        }
        finally
        {
            IsInitialDiscovering = false;
        }
    }

    /// <summary>
    /// Broadcasts a GrblHAL UDP discovery probe and populates <see cref="DiscoveredControllers"/>.
    /// </summary>
    [RelayCommand]
    private async Task DiscoverAsync(CancellationToken ct)
    {
        await RunDiscoveryAsync(isPoll: false, ct);
    }

    private async Task RunDiscoveryAsync(bool isPoll, CancellationToken ct)
    {
        if (_discoveryService is null)
        {
            DiscoveryStatus = "탐색 서비스를 사용할 수 없습니다.";
            return;
        }

        bool showInitialOverlay = !_hasCompletedInitialDiscovery;
        IsDiscovering = true;
        if (showInitialOverlay)
            IsInitialDiscovering = true;

        if (!isPoll)
        {
            LastError = string.Empty;
            DiscoveryStatus = "탐색 중...";
        }

        try
        {
            IReadOnlyList<DiscoveredController> found = await _discoveryService
                .DiscoverAsync(ct: ct);

            ApplyDiscoveredControllers(found, preserveSelection: isPoll);
            _hasCompletedInitialDiscovery = true;
        }
        catch (OperationCanceledException)
        {
            if (!isPoll)
                DiscoveryStatus = "탐색이 취소되었습니다.";
        }
        catch (Exception ex)
        {
            _hasCompletedInitialDiscovery = true;
            if (!isPoll)
            {
                DiscoveryStatus = string.Empty;
                LastError = ex.Message;
            }
        }
        finally
        {
            if (showInitialOverlay)
                IsInitialDiscovering = false;
            IsDiscovering = false;
        }
    }

    /// <summary>
    /// Scans the local network for a GrblHAL controller and opens a Raw TCP connection to the first
    /// connectable one.
    /// </summary>
    public async Task<bool> TryAutoConnectDiscoveredAsync(
        TimeSpan? timeout = null,
        int port = GrblHalDiscoveryProtocol.DefaultPort,
        CancellationToken ct = default)
    {
        if (_discoveryService is null || IsConnected)
            return false;

        IsDiscovering = true;
        try
        {
            IReadOnlyList<DiscoveredController> found = await _discoveryService
                .DiscoverAsync(timeout, port, ct);

            ApplyDiscoveredControllers(found, preserveSelection: false);

            DiscoveredController? target = found.FirstOrDefault(c => c.HasConnectablePort);
            if (target is null)
                return false;

            SelectedDiscoveredController = target;
            if (!TryApplyEndpoint(target))
                return false;

            await ConnectAsync(ct);
            return IsConnected;
        }
        finally
        {
            IsDiscovering = false;
        }
    }

    private void EnsureSimulatorInDiscoveredList()
    {
        if (!IsSimulatorAvailable)
            return;

        if (!DiscoveredControllers.Contains(BuiltInSimulatorItem))
            DiscoveredControllers.Add(BuiltInSimulatorItem);
    }

    private void ApplyDiscoveredControllers(IReadOnlyList<DiscoveredController> found, bool preserveSelection)
    {
        if (preserveSelection)
        {
            SyncDiscoveredControllers(found);
            DiscoveryStatus = found.Count == 0
                ? "발견된 제어기(컨트롤러)가 없습니다."
                : $"{found.Count}개의 제어기(컨트롤러) 발견됨";
            return;
        }

        DiscoveredControllers.Clear();
        foreach (DiscoveredController controller in found)
            DiscoveredControllers.Add(controller);
        EnsureSimulatorInDiscoveredList();

        if (found.Count == 0)
        {
            SelectedDiscoveredController = null;
            DiscoveryStatus = "발견된 제어기(컨트롤러)가 없습니다.";
            return;
        }

        DiscoveryStatus = $"{found.Count}개의 제어기(컨트롤러) 발견됨";
        DiscoveredController preferred = found.FirstOrDefault(c => c.HasConnectablePort) ?? found[0];
        SelectedDiscoveredController = preferred;
        TryApplyEndpoint(preferred);
    }

    private void SyncDiscoveredControllers(IReadOnlyList<DiscoveredController> found)
    {
        DiscoveredController? previous = SelectedDiscoveredController;

        for (int i = DiscoveredControllers.Count - 1; i >= 0; i--)
        {
            DiscoveredController existing = DiscoveredControllers[i];
            if (existing.IsSimulator && IsSimulatorAvailable)
                continue;
            if (!found.Contains(existing))
                DiscoveredControllers.RemoveAt(i);
        }

        for (int i = 0; i < found.Count; i++)
        {
            DiscoveredController item = found[i];
            int existingIndex = DiscoveredControllers.IndexOf(item);
            if (existingIndex < 0)
                DiscoveredControllers.Insert(i, item);
            else if (existingIndex != i)
                DiscoveredControllers.Move(existingIndex, i);
        }

        EnsureSimulatorInDiscoveredList();

        if (previous is not null && !DiscoveredControllers.Contains(previous))
            SelectedDiscoveredController = null;
    }

    /// <summary>
    /// Connects to the specified discovered controller (e.g. on list double-click) and closes the
    /// connection dialog if the connection succeeds.
    /// </summary>
    [RelayCommand]
    private async Task ConnectControllerAsync(DiscoveredController? controller, CancellationToken ct)
    {
        if (controller is null || IsConnected)
            return;

        SelectedDiscoveredController = controller;
        await ConnectAsync(ct);
    }

    private bool TryApplyEndpoint(DiscoveredController controller)
    {
        if (!controller.TryGetPreferredEndpoint(out StreamType type, out string endpoint, out _))
            return false;

        _isApplyingDiscoveredEndpoint = true;
        try
        {
            StreamType = type;
            ConnectionString = endpoint;
        }
        finally
        {
            _isApplyingDiscoveredEndpoint = false;
        }
        return true;
    }

    partial void OnIsManualConnectionExpandedChanged(bool value)
    {
        if (value)
        {
            CancelDiscoveryLoop();
            return;
        }

        if (SelectedDiscoveredController is not null)
            TryApplyEndpoint(SelectedDiscoveredController);

        if (_isDiscoveryPollingDesired)
            BeginDiscoveryLoop();
    }

    private void ClearDiscoveredSelectionIfManual()
    {
        if (!_isApplyingDiscoveredEndpoint && !IsManualConnectionExpanded && SelectedDiscoveredController is not null)
            SelectedDiscoveredController = null;
    }

    partial void OnSelectedDiscoveredControllerChanged(DiscoveredController? value)
    {
        if (value is not null && !value.IsSimulator && !IsManualConnectionExpanded)
            TryApplyEndpoint(value);
    }

    /// <summary>True when the bundled firmware simulator binary is available on disk.</summary>
    public bool IsSimulatorAvailable => _simulatorRunner?.IsAvailable == true;

    /// <summary>True when the bundled firmware simulator can be started and connected.</summary>
    public bool CanConnectSimulator => ConnectionState == ConnectionDialogState.Disconnected && IsSimulatorAvailable;

    /// <summary>
    /// Starts the bundled firmware simulator (<c>grblHAL_sim.exe</c>) on a free loopback port and
    /// connects to it over TCP. Stops the simulator if the connection attempt fails.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanConnectSimulator))]
    private async Task ConnectSimulatorAsync(CancellationToken ct)
    {
        if (_simulatorRunner is null || IsConnecting)
            return;

        LastError = string.Empty;
        StopSerialPortProbing();
        CancelDiscoveryLoop();

        try
        {
            string endpoint = await _simulatorRunner.StartAsync(ct);
            IsManualConnectionExpanded = false;
            EnsureSimulatorInDiscoveredList();
            SelectedDiscoveredController = BuiltInSimulatorItem;
            _isApplyingDiscoveredEndpoint = true;
            try
            {
                StreamType = StreamType.Tcp;
                ConnectionString = endpoint;
            }
            finally
            {
                _isApplyingDiscoveredEndpoint = false;
            }

            await _commService.ConnectAsync(StreamType.Tcp, endpoint, ct);

            if (!string.IsNullOrEmpty(_commService.LastError))
            {
                _simulatorRunner.Stop();
                LastError = _commService.LastError;
            }
            else if (!IsConnected && _commService.ActiveStream?.IsOpen != true)
            {
                _simulatorRunner.Stop();
                LastError = "Connection failed — stream not open.";
            }
            else
            {
                // Ensure the bundled simulator exposes a usable spindle range (0–24,000 RPM)
                // and max feed rate (15,000 mm/min) for console testing without modifying real firmware sources.
                _machineState?.SetSpindleRange(0, 24000);
                _machineState?.SetMaxFeedRate(15000);
                _ = Task.Run(async () =>
                {
                    await Task.Delay(500).ConfigureAwait(false);
                    if (_commService.ActiveStream?.IsOpen != true)
                        return;

                    _commService.WriteCommand("$30=24000");
                    _commService.WriteCommand("$110=15000");
                    _commService.WriteCommand("$111=15000");
                    _commService.WriteCommand("$112=15000");
                });

                _lastConnectionStore?.Save(new LastConnectionProfile(
                    IsManual: false,
                    StreamType: StreamType.Tcp,
                    ConnectionString: endpoint,
                    BaudRate: BaudRate,
                    IsSimulator: true));
                _dispatcher.Post(() => OnClose?.Invoke());
            }
        }
        catch (Exception ex)
        {
            _simulatorRunner.Stop();
            LastError = ex.Message;
        }
    }

    /// <summary>
    /// Open a communication stream to the controller.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync(CancellationToken ct)
    {
        if (IsConnecting)
            return;

        if (!IsManualConnectionExpanded && SelectedDiscoveredController?.IsSimulator == true)
        {
            await ConnectSimulatorAsync(ct);
            return;
        }

        LastError = string.Empty;

        // Release any in-flight $300 serial port probe before opening the real link.
        Task? pendingProbe = _portProbeTask;
        StopSerialPortProbing();
        if (StreamType == StreamType.Serial && pendingProbe is not null)
        {
            try
            {
                await pendingProbe.WaitAsync(TimeSpan.FromMilliseconds(400), ct);
            }
            catch
            {
                // Cancellation or probe timeout; proceed to open the link.
            }
        }

        try
        {
            await _commService.ConnectAsync(StreamType, ConnectionString, ct);

            if (!string.IsNullOrEmpty(_commService.LastError))
            {
                LastError = _commService.LastError;
            }
            else if (!IsConnected && _commService.ActiveStream?.IsOpen != true)
            {
                // IsConnected comes from the service's own Connected/Disconnected events, which may
                // still be queued on the UI dispatcher when ConnectAsync returns.
                LastError = "Connection failed — stream not open.";
            }
            else
            {
                _lastConnectionStore?.Save(new LastConnectionProfile(
                    IsManual: IsManualConnectionExpanded,
                    StreamType: StreamType,
                    ConnectionString: ConnectionString,
                    BaudRate: BaudRate));
                _dispatcher.Post(() => OnClose?.Invoke());
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
    }

    /// <summary>
    /// Close the active communication stream.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsConnected))]
    private async Task DisconnectAsync()
    {
        try
        {
            await _commService.DisconnectAsync();
        }
        finally
        {
            // The service raises Disconnected (which clears IsConnected); the error is cleared here
            // because it belongs to the attempt, not to the link.
            LastError = string.Empty;
        }
    }

    private void ApplyLastConnection(LastConnectionProfile profile)
    {
        if (profile.BaudRate > 0)
            BaudRate = profile.BaudRate;

        if (profile.IsSimulator && _simulatorRunner?.IsAvailable == true)
        {
            EnsureSimulatorInDiscoveredList();
            IsManualConnectionExpanded = false;
            SelectedDiscoveredController = BuiltInSimulatorItem;
            return;
        }

        StreamType = profile.StreamType;

        if (!string.IsNullOrWhiteSpace(profile.ConnectionString))
        {
            if (profile.StreamType == StreamType.Serial)
                PortName = profile.ConnectionString;
            ConnectionString = profile.ConnectionString;
        }

        IsManualConnectionExpanded = profile.IsManual;
    }

    partial void OnManualConnectionModeChanged(ManualConnectionMode value)
    {
        if (_syncingConnectionMode)
            return;

        ClearDiscoveredSelectionIfManual();

        _syncingConnectionMode = true;
        try
        {
            StreamType = value switch
            {
                ManualConnectionMode.Serial => StreamType.Serial,
                _ => StreamType.Tcp,
            };
        }
        finally
        {
            _syncingConnectionMode = false;
        }
    }

    /// <summary>
    /// Update connection string when serial port selection changes.
    /// </summary>
    partial void OnSelectedSerialPortChanged(SerialPortOption? value)
    {
        if (value is not null && !PortName.Equals(value.PortName, StringComparison.OrdinalIgnoreCase))
            PortName = value.PortName;
    }

    /// <summary>
    /// Update connection string when serial port name changes.
    /// </summary>
    partial void OnPortNameChanged(string value)
    {
        ClearDiscoveredSelectionIfManual();

        if (StreamType == StreamType.Serial)
            ConnectionString = value;

        SerialPortOption? matching = AvailablePorts.FirstOrDefault(
            p => p.PortName.Equals(value, StringComparison.OrdinalIgnoreCase));
        if (matching is not null && !ReferenceEquals(SelectedSerialPort, matching))
            SelectedSerialPort = matching;
    }

    /// <summary>
    /// Rebuild connection string when stream type changes.
    /// </summary>
    partial void OnStreamTypeChanged(StreamType value)
    {
        ClearDiscoveredSelectionIfManual();

        if (!_syncingConnectionMode)
        {
            _syncingConnectionMode = true;
            try
            {
                ManualConnectionMode = value == StreamType.Serial
                    ? ManualConnectionMode.Serial
                    : ManualConnectionMode.Tcp;
            }
            finally
            {
                _syncingConnectionMode = false;
            }
        }

        ConnectionString = value switch
        {
            StreamType.Serial => PortName,
            // Telnet / raw TCP / WebSocket: the operator's typed host is not remembered across a type
            // switch (the string only ever held one endpoint), so start from the standard host.
            _ => ComposeEndpoint(value, DefaultHost, DefaultPort(value)),
        };
    }

    /// <summary>
    /// Host and Port are views over the string, so the dialog's fields have to hear about it when
    /// anything replaces the string — the stream-type switch above, or a caller (debug auto-connect, a
    /// UI scenario) assigning the connection string directly.
    /// </summary>
    partial void OnConnectionStringChanged(string value)
    {
        OnPropertyChanged(nameof(Host));
        OnPropertyChanged(nameof(Port));
    }

    /// <summary>The default TCP port for a stream type (serial has none).</summary>
    private static int DefaultPort(StreamType type) => type switch
    {
        StreamType.Telnet => 23,
        StreamType.Tcp => 8887,
        StreamType.WebSocket => 81,
        _ => 0,
    };

    /// <summary>Builds the connection string for a network endpoint.</summary>
    private static string ComposeEndpoint(StreamType type, string host, int port) =>
        type == StreamType.WebSocket ? $"ws://{host}:{port}" : $"{host}:{port}";

    /// <summary>
    /// Splits a network connection string into host and port, understanding the WebSocket scheme
    /// (<c>ws://</c> / <c>wss://</c>) and a bracketed IPv6 literal. A string with no usable port
    /// reports 0 so the caller can substitute the type's default.
    /// </summary>
    private static (string Host, int Port) SplitEndpoint(string connectionString)
    {
        string value = connectionString;

        if (value.StartsWith("ws://", StringComparison.OrdinalIgnoreCase))
            value = value[5..];
        else if (value.StartsWith("wss://", StringComparison.OrdinalIgnoreCase))
            value = value[6..];

        if (value.StartsWith('['))
        {
            int close = value.IndexOf(']');
            if (close >= 0)
            {
                string host = value[1..close];
                string rest = value[(close + 1)..].TrimStart(':');
                return (host, int.TryParse(rest, out int v6Port) ? v6Port : 0);
            }
        }

        int colon = value.LastIndexOf(':');
        return colon < 0
            ? (value, 0)
            : (value[..colon], int.TryParse(value[(colon + 1)..], out int port) ? port : 0);
    }
}
