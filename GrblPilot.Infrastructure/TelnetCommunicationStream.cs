/*
 * TelnetCommunicationStream.cs - part of ioSender Infrastructure library
 *
 * v0.01 / 2025-07-11 / Io Engineering (Terje Io)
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

using System.Net.Sockets;
using System.Text;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;

namespace GrblPilot.Infrastructure;

/// <summary>Telnet (raw TCP) communication stream implementing <see cref="ICommunicationStream"/>.</summary>
public class TelnetCommunicationStream : ICommunicationStream, IConnectionLostNotifier
{
    private const int KeepAliveTimeSeconds = 15;
    private const int KeepAliveIntervalSeconds = 5;
    private const int KeepAliveRetryCount = 3;

    private TcpClient? _tcpClient;
    private NetworkStream? _networkStream;
    private readonly byte[] _buffer = new byte[512];
    private readonly StringBuilder _input = new(1024);
    private readonly object _writeLock = new();
    private volatile CommandState _state = CommandState.ACK;
    private volatile bool _closed;
    private volatile bool _intentionalClose;
    private int _lostNotified;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;

    public event EventHandler<string>? DataReceived;
    public event EventHandler<string>? ConnectionLost;

    public TelnetCommunicationStream(string host, int port = 23)
    {
        Host = host;
        Port = port;
    }

    public string Host { get; }
    public int Port { get; }
    public string? LastError { get; private set; }

    public bool IsOpen => !_closed && _tcpClient?.Connected == true;
    public int OutCount => 0;
    public StreamType Type { get; set; } = StreamType.Telnet;
    public CommandState State { get => _state; set => _state = value; }

    public int ReadByte()
    {
        lock (_input)
        {
            if (_input.Length == 0) return -1;
            int c = _input[0];
            _input.Remove(0, 1);
            return c;
        }
    }

    public void WriteByte(byte data)
    {
        string? lostReason = null;
        lock (_writeLock)
        {
            if (_closed || _networkStream is null)
                return;
            try { _networkStream.WriteByte(data); }
            catch (Exception ex)
            {
                LastError = ex.Message;
                _closed = true;
                lostReason = $"Socket write error: {ex.Message}";
            }
        }
        if (lostReason is not null)
            NotifyConnectionLost(lostReason);
    }

    public void WriteBytes(byte[] bytes, int length)
    {
        string? lostReason = null;
        lock (_writeLock)
        {
            if (_closed || _networkStream is null)
                return;
            try { _networkStream.Write(bytes, 0, length); }
            catch (Exception ex)
            {
                LastError = ex.Message;
                _closed = true;
                lostReason = $"Socket write error: {ex.Message}";
            }
        }
        if (lostReason is not null)
            NotifyConnectionLost(lostReason);
    }

    public void WriteCommand(string command)
    {
        _state = CommandState.AwaitAck;
        if (GrblConstants.IsRealTimeSingleChar(command))
            WriteByte((byte)command[0]);
        else
        {
            // Send a single CR terminator (matching Serial/WebSocket) so firmware that treats
            // stray LF bytes as an empty line cannot emit an extra "ok" after a command response.
            byte[] bytes = Encoding.UTF8.GetBytes(command + "\r");
            string? lostReason = null;
            lock (_writeLock)
            {
                if (_closed || _networkStream is null)
                    return;
                try { _networkStream.Write(bytes, 0, bytes.Length); }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    _closed = true;
                    lostReason = $"Socket write error: {ex.Message}";
                }
            }
            if (lostReason is not null)
                NotifyConnectionLost(lostReason);
        }
    }

    public void PurgeQueue()
    {
        if (_networkStream != null)
            try { while (_networkStream.DataAvailable) _networkStream.ReadByte(); } catch { }
        lock (_input) { _input.Clear(); }
    }

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        LastError = null;
        try
        {
            _tcpClient = new TcpClient();
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));
            await _tcpClient.ConnectAsync(Host, Port, timeoutCts.Token);
            _tcpClient.NoDelay = true;
            ConfigureTcpKeepAlive(_tcpClient.Client);
            _networkStream = _tcpClient.GetStream();
            _intentionalClose = false;
            _lostNotified = 0;
            _closed = false;
            _readCts = new CancellationTokenSource();
            _readTask = Task.Run(() => ReadLoopAsync(_readCts.Token));
        }
        catch (OperationCanceledException)
        {
            _tcpClient?.Close();
            _tcpClient = null;
            if (!ct.IsCancellationRequested) LastError = "Connection timed out after 5 seconds";
        }
        catch (Exception ex)
        {
            _tcpClient?.Close();
            _tcpClient = null;
            LastError = ex.Message;
        }
    }

    public void Close()
    {
        _intentionalClose = true;
        _closed = true;
        _readCts?.Cancel();
        try { _readTask?.Wait(TimeSpan.FromSeconds(2)); } catch { }
        if (_networkStream != null)
        {
            try { _networkStream.Close(300); } catch { }
            _networkStream = null;
        }
        if (_tcpClient != null)
        {
            try { _tcpClient.Close(); } catch { }
            _tcpClient = null;
        }
    }

    private static void ConfigureTcpKeepAlive(Socket socket)
    {
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, KeepAliveTimeSeconds);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, KeepAliveIntervalSeconds);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, KeepAliveRetryCount);
        }
        catch (Exception ex) when (ex is PlatformNotSupportedException or SocketException or NotSupportedException)
        {
            // Older platforms may not expose granular TCP keep-alive options; app-level polling covers them.
        }
    }

    private void NotifyConnectionLost(string reason)
    {
        if (_intentionalClose)
            return;

        if (Interlocked.Exchange(ref _lostNotified, 1) == 0)
            ConnectionLost?.Invoke(this, reason);
    }

    public void Dispose()
    {
        Close();
        GC.SuppressFinalize(this);
    }

    private static int FindNewline(StringBuilder sb)
    {
        for (int i = 0; i < sb.Length; i++)
            if (sb[i] == '\n') return i;
        return -1;
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _networkStream != null)
        {
            int bytesRead;
            try { bytesRead = await _networkStream.ReadAsync(_buffer, 0, _buffer.Length, ct); }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    LastError = ex.Message;
                    _closed = true;
                    NotifyConnectionLost($"Socket read error: {ex.Message}");
                }
                else
                {
                    _closed = true;
                }
                break;
            }
            if (bytesRead == 0)
            {
                _closed = true;
                LastError = "Remote host closed the connection (EOF).";
                NotifyConnectionLost(LastError);
                break;
            }

            // Take the complete lines out under the lock, then raise them outside of it: every
            // subscriber (protocol parsing, the status views, the job's acknowledgements) runs on
            // this thread, and one of them must not be able to hold the stream's lock or, worse,
            // end the loop. When the loop ends the app goes deaf - no status reports and no
            // acknowledgements - which looks exactly like a frozen window.
            List<string> lines = [];

            lock (_input)
            {
                _input.Append(Encoding.ASCII.GetString(_buffer, 0, bytesRead));

                int pos;
                while ((pos = FindNewline(_input)) >= 0)
                {
                    string line = _input.ToString(0, pos);
                    if (line.EndsWith('\r')) line = line[..^1];
                    _input.Remove(0, pos + 1);
                    if (line.Length > 0)
                        lines.Add(line);
                }
            }

            foreach (string line in lines)
            {
                _state = line == "ok" ? CommandState.ACK
                    : line.StartsWith("error") ? CommandState.NAK : CommandState.DataReceived;

                RaiseDataReceived(line);
            }
        }
    }

    /// <summary>
    /// Hand one line to the subscribers, keeping the link alive if one of them throws.
    /// </summary>
    private void RaiseDataReceived(string line)
    {
        try
        {
            DataReceived?.Invoke(this, line);
        }
        catch (Exception ex)
        {
            // Reported through LastError instead of thrown: dropping the connection because a
            // display update failed would hide the failure and stop the machine's feedback.
            LastError = $"A subscriber failed on \"{line}\": {ex.Message}";
        }
    }
}
