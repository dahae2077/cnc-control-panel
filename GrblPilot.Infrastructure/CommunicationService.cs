/*
 * CommunicationService.cs - part of ioSender Infrastructure library
 *
 * v0.02 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2018-2025, Io Engineering (Terje Io)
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

using GrblPilot.Core.Communication;
using GrblPilot.Core.Protocol;

namespace GrblPilot.Infrastructure;

/// <summary>Replaces the old <c>Comms.com</c> static singleton. Manages the active communication stream.</summary>
public interface ICommunicationService
{
    ICommunicationStream? ActiveStream { get; }
    string? LastError { get; }
    Task ConnectAsync(StreamType type, string connectionString, CancellationToken ct = default);
    Task DisconnectAsync();
    void WriteCommand(string command);
    void WriteByte(byte data);

    /// <summary>Fired when a connection is successfully established.</summary>
    event EventHandler? Connected;

    /// <summary>
    /// Fired when there is no open link any more: the operator disconnected, or a connect attempt
    /// failed. Controls that only mean something at the controller key off this.
    /// </summary>
    event EventHandler? Disconnected;
}

/// <summary>
/// Default implementation of <see cref="ICommunicationService"/>. Opens a transport by picking the
/// <see cref="IStreamConnector"/> registered for the requested <see cref="StreamType"/>, then hands
/// the stream to the controller protocol. Neither the connector list nor the protocol is named
/// here, so a new transport or a custom controller protocol is a registration, not a code change.
/// </summary>
public class CommunicationService : ICommunicationService, IDisposable
{
    private readonly IReadOnlyList<IStreamConnector> _connectors;
    private readonly IControllerProtocol _controller;
    private readonly object _lock = new();
    private readonly SemaphoreSlim _connectGate = new(1, 1);
    private ICommunicationStream? _activeStream;

    public event EventHandler? Connected;
    public event EventHandler? Disconnected;

    public CommunicationService(IEnumerable<IStreamConnector> connectors, IControllerProtocol controller)
    {
        _connectors = connectors?.ToList() ?? throw new ArgumentNullException(nameof(connectors));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
    }

    public ICommunicationStream? ActiveStream
    {
        get { lock (_lock) return _activeStream; }
        private set { lock (_lock) _activeStream = value; }
    }

    public string? LastError { get; private set; }

    public async Task ConnectAsync(StreamType type, string connectionString, CancellationToken ct = default)
    {
        await _connectGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            DisconnectCore();
            LastError = null;

            IStreamConnector? connector = _connectors.FirstOrDefault(c => c.Type == type);
            if (connector is null)
            {
                LastError = $"No connector is registered for {type}.";
                Disconnected?.Invoke(this, EventArgs.Empty);
                return;
            }

            StreamConnection result = await connector
                .ConnectAsync(connectionString, stream => _controller.SetStream(stream), ct)
                .ConfigureAwait(false);

            ActiveStream = result.Stream;
            LastError = result.Error;

            if (LastError != null || ActiveStream?.IsOpen != true)
            {
                ActiveStream?.Dispose();
                ActiveStream = null;
                Disconnected?.Invoke(this, EventArgs.Empty);
            }
            else if (ActiveStream != null)
            {
                Connected?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            _connectGate.Release();
        }
    }

    public async Task DisconnectAsync()
    {
        await _connectGate.WaitAsync().ConfigureAwait(false);
        try
        {
            DisconnectCore();
        }
        finally
        {
            _connectGate.Release();
        }
    }

    private void DisconnectCore()
    {
        lock (_lock)
        {
            _activeStream?.Dispose();
            _activeStream = null;
        }

        Disconnected?.Invoke(this, EventArgs.Empty);
    }

    public void WriteCommand(string command)
    {
        ICommunicationStream? stream;
        lock (_lock) stream = _activeStream;
        stream?.WriteCommand(command);
    }

    public void WriteByte(byte data)
    {
        ICommunicationStream? stream;
        lock (_lock) stream = _activeStream;
        stream?.WriteByte(data);
    }

    public void Dispose()
    {
        lock (_lock) { _activeStream?.Dispose(); _activeStream = null; }
        _connectGate.Dispose();
        GC.SuppressFinalize(this);
    }
}
