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

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GrblPilot.Core.Communication;
using GrblPilot.Infrastructure;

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
public partial class ConnectionViewModel : ObservableObject
{
    /// <summary>Host offered when a network connection is first selected.</summary>
    private const string DefaultHost = "192.168.1.1";

    private readonly ICommunicationService _commService;

    /// <summary>
    /// Baud rates offered by the connection settings dialog. Items are integers so the
    /// combo box can bind the selection straight to <see cref="BaudRate"/>.
    /// </summary>
    public IReadOnlyList<int> BaudRates { get; } = [9600, 38400, 115200, 230400];

    /// <summary>
    /// Stream types offered by the connection settings dialog: a serial port, telnet, raw TCP or a
    /// WebSocket — the four ways a controller is reached over a cable or the network. Items are the
    /// enum values themselves so the combo box can bind the selection straight to
    /// <see cref="StreamType"/>.
    /// </summary>
    public IReadOnlyList<StreamType> StreamTypes { get; } =
        [StreamType.Serial, StreamType.Telnet, StreamType.Tcp, StreamType.WebSocket];

    public ConnectionViewModel(ICommunicationService commService)
    {
        _commService = commService;

        // The service is the source of truth for the link: it raises Connected when a stream opens
        // and Disconnected when one fails to or the operator closes it. Everything that only means
        // something at the controller (Home, Unlock, Reset, Cycle Start, Feed Hold) keys off this.
        IsConnected = commService.ActiveStream?.IsOpen == true;
        commService.Connected += (_, _) => IsConnected = true;
        commService.Disconnected += (_, _) => IsConnected = false;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotConnected))]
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
    /// to the stream type's default port (23 / 5000 / 81) when the string carries none.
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
    /// Open a communication stream to the controller.
    /// </summary>
    [RelayCommand]
    private async Task ConnectAsync(CancellationToken ct)
    {
        LastError = string.Empty;

        try
        {
            await _commService.ConnectAsync(StreamType, ConnectionString, ct);

            if (_commService.LastError != null)
            {
                LastError = _commService.LastError;
            }
            else if (!IsConnected)
            {
                // IsConnected comes from the service's own Connected/Disconnected events, so a
                // stream that never opened has already reported it.
                LastError = "Connection failed — stream not open.";
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            IsConnected = false;
        }
    }

    /// <summary>
    /// Close the active communication stream.
    /// </summary>
    [RelayCommand]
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
        StreamType.Tcp => 5000,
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
