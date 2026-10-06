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
public partial class ConnectionViewModel : ObservableObject
{
    private readonly ICommunicationService _commService;

    /// <summary>
    /// Baud rates offered by the connection settings dialog. Items are integers so the
    /// combo box can bind the selection straight to <see cref="BaudRate"/>.
    /// </summary>
    public IReadOnlyList<int> BaudRates { get; } = [9600, 38400, 115200, 230400];

    /// <summary>
    /// Stream types offered by the connection settings dialog. Items are the enum values
    /// themselves so the combo box can bind the selection straight to <see cref="StreamType"/>.
    /// </summary>
    public IReadOnlyList<StreamType> StreamTypes { get; } = [StreamType.Serial, StreamType.Telnet, StreamType.Tcp];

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
    private StreamType _streamType = StreamType.Serial;

    [ObservableProperty]
    private string _connectionString = "COM1";

    [ObservableProperty]
    private string _lastError = string.Empty;

    /// <summary>Inverse of IsConnected for UI bindings that need a "can connect" guard.</summary>
    public bool IsNotConnected => !IsConnected;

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
            StreamType.Telnet => "192.168.1.1:23",
            StreamType.Tcp => "192.168.1.1:5000",
            _ => ConnectionString
        };
    }
}
