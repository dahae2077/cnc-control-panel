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
    bool IsConnecting => false;
    string? LastError { get; }
    StreamType? LastStreamType => null;
    string? LastConnectionString => null;
    Task ConnectAsync(StreamType type, string connectionString, CancellationToken ct = default);
    Task DisconnectAsync();
    Task ReportConnectionLostAsync(string reason) => DisconnectAsync();
    void WriteCommand(string command);
    void WriteByte(byte data);

    /// <summary>Fired when a connection attempt begins.</summary>
    event EventHandler? Connecting
    {
        add { }
        remove { }
    }

    /// <summary>Fired when a connection is successfully established.</summary>
    event EventHandler? Connected;

    /// <summary>
    /// Fired when there is no open link any more: the operator disconnected, or a connect attempt
    /// failed. Controls that only mean something at the controller key off this.
    /// </summary>
    event EventHandler? Disconnected;

    /// <summary>
    /// Fired when an active link drops unexpectedly (socket error, EOF, or heartbeat timeout).
    /// </summary>
    event EventHandler<string>? ConnectionLost
    {
        add { }
        remove { }
    }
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
    private IConnectionLostNotifier? _activeNotifier;
    private int _reportingLoss;
    private volatile bool _isConnecting;

    public bool IsConnecting => _isConnecting;

    public event EventHandler? Connecting;
    public event EventHandler? Connected;
    public event EventHandler? Disconnected;
    public event EventHandler<string>? ConnectionLost;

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
    public StreamType? LastStreamType { get; private set; }
    public string? LastConnectionString { get; private set; }

    public async Task ConnectAsync(StreamType type, string connectionString, CancellationToken ct = default)
    {
        await _connectGate.WaitAsync(ct).ConfigureAwait(false);
        bool connected = false;
        try
        {
            DisconnectCore();
            LastError = null;
            _reportingLoss = 0;

            _isConnecting = true;
            Connecting?.Invoke(this, EventArgs.Empty);

            IStreamConnector? connector = _connectors.FirstOrDefault(c => c.Type == type);
            if (connector is null)
            {
                LastError = $"No connector is registered for {type}.";
                _isConnecting = false;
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
                _controller.SetStream(new NullCommunicationStream());
                _isConnecting = false;
                Disconnected?.Invoke(this, EventArgs.Empty);
            }
            else if (ActiveStream != null)
            {
                LastStreamType = type;
                LastConnectionString = connectionString;
                AttachNotifier(ActiveStream);
                _isConnecting = false;
                connected = true;
                Connected?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            if (!connected && _isConnecting)
            {
                _isConnecting = false;
                Disconnected?.Invoke(this, EventArgs.Empty);
            }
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

    public async Task ReportConnectionLostAsync(string reason)
    {
        if (Interlocked.Exchange(ref _reportingLoss, 1) != 0)
            return;

        await _connectGate.WaitAsync().ConfigureAwait(false);
        try
        {
            bool hadActive;
            lock (_lock)
                hadActive = _activeStream is not null;

            if (!hadActive)
                return;

            LastError = reason;
            DisconnectCore(raiseDisconnected: false);
            ConnectionLost?.Invoke(this, reason);
            Disconnected?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            _connectGate.Release();
        }
    }

    private void AttachNotifier(ICommunicationStream stream)
    {
        DetachNotifier();
        if (stream is IConnectionLostNotifier notifier)
        {
            _activeNotifier = notifier;
            notifier.ConnectionLost += OnStreamConnectionLost;
        }
    }

    private void DetachNotifier()
    {
        IConnectionLostNotifier? notifier;
        lock (_lock)
        {
            notifier = _activeNotifier;
            _activeNotifier = null;
        }

        if (notifier is not null)
            notifier.ConnectionLost -= OnStreamConnectionLost;
    }

    private void OnStreamConnectionLost(object? sender, string reason)
    {
        _ = Task.Run(() => ReportConnectionLostAsync(reason));
    }

    private void DisconnectCore(bool raiseDisconnected = true)
    {
        ICommunicationStream? stream;
        lock (_lock)
        {
            stream = _activeStream;
            _activeStream = null;
        }

        DetachNotifier();

        // Detach the protocol from the dying stream and cancel any pending command waiters
        // before disposing the socket so stale commands cannot leak into a future session.
        _controller.SetStream(new NullCommunicationStream());
        stream?.Dispose();

        if (raiseDisconnected && stream is not null)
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
