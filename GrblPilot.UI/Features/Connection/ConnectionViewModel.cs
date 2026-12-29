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
using GrblPilot.Infrastructure;
using GrblPilot.UI.Services;

namespace GrblPilot.UI.Features.Connection;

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

    private readonly ICommunicationService _commService;
    private readonly IGrblHalDiscoveryService? _discoveryService;
    private readonly IUiDispatcher _dispatcher;
    private CancellationTokenSource? _pollingCts;
    private Task? _pollingTask;
    private bool _hasCompletedInitialDiscovery;
    private bool _hasAttemptedSingleAutoConnect;

    /// <inheritdoc />
    public Action? OnClose { get; set; }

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

    public ConnectionViewModel(
        ICommunicationService commService,
        IGrblHalDiscoveryService? discoveryService = null,
        IUiDispatcher? dispatcher = null)
    {
        _commService = commService;
        _discoveryService = discoveryService;
        _dispatcher = dispatcher ?? new ImmediateUiDispatcher();

        // The service is the source of truth for the link: it raises Connected when a stream opens
        // and Disconnected when one fails to or the operator closes it. Everything that only means
        // something at the controller (Home, Unlock, Reset, Cycle Start, Feed Hold) keys off this.
        // Marshal onto the UI thread because CanExecuteChanged (e.g. DisconnectCommand on a MenuItem)
        // is not auto-marshaled by WPF.
        IsConnected = commService.ActiveStream?.IsOpen == true;
        commService.Connected += (_, _) => _dispatcher.Post(() => IsConnected = true);
        commService.Disconnected += (_, _) => _dispatcher.Post(() => IsConnected = false);
    }

    /// <summary>Controllers found by the most recent UDP discovery scan.</summary>
    public ObservableCollection<DiscoveredController> DiscoveredControllers { get; } = [];

    [ObservableProperty]
    private DiscoveredController? _selectedDiscoveredController;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanDiscover))]
    private bool _isDiscovering;

    [ObservableProperty]
    private bool _isInitialDiscovering;

    [ObservableProperty]
    private string _discoveryStatus = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotConnected))]
    [NotifyPropertyChangedFor(nameof(CanDiscover))]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    [NotifyCanExecuteChangedFor(nameof(DisconnectCommand))]
    private bool _isConnected;

    [ObservableProperty]
    private string _portName = "COM1";

    [ObservableProperty]
    private int _baudRate = 115200;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSerial))]
    [NotifyPropertyChangedFor(nameof(IsNetwork))]
    private StreamType _streamType = StreamType.Serial;

    [ObservableProperty]
    private string _connectionString = "COM1";

    [ObservableProperty]
    private string _lastError = string.Empty;

    /// <summary>Inverse of IsConnected for UI bindings that need a "can connect" guard.</summary>
    public bool IsNotConnected => !IsConnected;

    /// <summary>True when a UDP controller scan can be started.</summary>
    public bool CanDiscover => IsNotConnected && !IsDiscovering && _discoveryService is not null;

    /// <summary>True when the selected stream is a serial port (the dialog shows port name + baud).</summary>
    public bool IsSerial => StreamType == StreamType.Serial;

    /// <summary>Inverse of <see cref="IsSerial"/>: telnet, raw TCP or WebSocket (host + port are shown).</summary>
    public bool IsNetwork => !IsSerial;

    /// <summary>
    /// Host / IP of the network link, read and written through <see cref="ConnectionString"/>.
    /// </summary>
    public string Host
    {
        get => SplitEndpoint(ConnectionString).Host;
        set => ConnectionString = ComposeEndpoint(StreamType, value, Port);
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
        set => ConnectionString = ComposeEndpoint(StreamType, Host, value);
    }

    /// <summary>
    /// Starts asynchronous background discovery polling while the connection dialog is open.
    /// Shows the initial centered indicator (<see cref="IsInitialDiscovering"/>) only for the
    /// first scan; subsequent polls update the list silently.
    /// </summary>
    public void StartDiscoveryPolling(TimeSpan? pollInterval = null)
    {
        StopDiscoveryPolling();

        if (_discoveryService is null || IsConnected)
            return;

        _hasCompletedInitialDiscovery = false;
        _hasAttemptedSingleAutoConnect = false;
        _pollingCts = new CancellationTokenSource();
        CancellationToken ct = _pollingCts.Token;
        TimeSpan interval = pollInterval is { } p && p >= TimeSpan.Zero ? p : DefaultPollInterval;

        _pollingTask = PollDiscoveryLoopAsync(interval, ct);
    }

    /// <summary>
    /// Stops background discovery polling when the connection dialog closes.
    /// </summary>
    public void StopDiscoveryPolling()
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
            DiscoveryStatus = "Discovery service unavailable.";
            return;
        }

        bool showInitialOverlay = !_hasCompletedInitialDiscovery;
        IsDiscovering = true;
        if (showInitialOverlay)
            IsInitialDiscovering = true;

        if (!isPoll)
        {
            LastError = string.Empty;
            DiscoveryStatus = "Scanning...";
        }

        try
        {
            IReadOnlyList<DiscoveredController> found = await _discoveryService
                .DiscoverAsync(ct: ct);

            ApplyDiscoveredControllers(found, preserveSelection: isPoll);
            _hasCompletedInitialDiscovery = true;

            if (ShouldAutoConnectSingle(found, isPoll))
            {
                if (isPoll)
                    _hasAttemptedSingleAutoConnect = true;

                DiscoveredController single = found[0];
                SelectedDiscoveredController = single;
                if (TryApplyEndpoint(single))
                    await ConnectAsync(ct);
            }
        }
        catch (OperationCanceledException)
        {
            if (!isPoll)
                DiscoveryStatus = "Scan canceled.";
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

    private bool ShouldAutoConnectSingle(IReadOnlyList<DiscoveredController> found, bool isPoll) =>
        IsNotConnected
        && found.Count == 1
        && found[0].HasConnectablePort
        && (!isPoll || !_hasAttemptedSingleAutoConnect);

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

    private void ApplyDiscoveredControllers(IReadOnlyList<DiscoveredController> found, bool preserveSelection)
    {
        if (preserveSelection)
        {
            SyncDiscoveredControllers(found);
            DiscoveryStatus = found.Count == 0
                ? "No GrblHAL controllers found."
                : $"{found.Count} controller(s) found.";
            return;
        }

        DiscoveredControllers.Clear();
        foreach (DiscoveredController controller in found)
            DiscoveredControllers.Add(controller);

        if (found.Count == 0)
        {
            SelectedDiscoveredController = null;
            DiscoveryStatus = "No GrblHAL controllers found.";
            return;
        }

        DiscoveryStatus = $"{found.Count} controller(s) found.";
        DiscoveredController preferred = found.FirstOrDefault(c => c.HasConnectablePort) ?? found[0];
        SelectedDiscoveredController = preferred;
        TryApplyEndpoint(preferred);
    }

    private void SyncDiscoveredControllers(IReadOnlyList<DiscoveredController> found)
    {
        DiscoveredController? previous = SelectedDiscoveredController;

        for (int i = DiscoveredControllers.Count - 1; i >= 0; i--)
        {
            if (!found.Contains(DiscoveredControllers[i]))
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

        StreamType = type;
        ConnectionString = endpoint;
        return true;
    }

    partial void OnSelectedDiscoveredControllerChanged(DiscoveredController? value)
    {
        if (value is not null)
            TryApplyEndpoint(value);
    }

    /// <summary>
    /// Open a communication stream to the controller.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsNotConnected))]
    private async Task ConnectAsync(CancellationToken ct)
    {
        LastError = string.Empty;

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
                _dispatcher.Post(() =>
                {
                    IsConnected = true;
                    OnClose?.Invoke();
                });
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            _dispatcher.Post(() => IsConnected = false);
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

    /// <summary>
    /// Update connection string when serial port name changes.
    /// </summary>
    partial void OnPortNameChanged(string value)
    {
        if (StreamType == StreamType.Serial)
            ConnectionString = value;
    }

    /// <summary>
    /// Rebuild connection string when stream type changes.
    /// </summary>
    partial void OnStreamTypeChanged(StreamType value)
    {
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
