/*
 * WebSocketCommunicationStream.cs - part of ioSender Infrastructure library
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

using System.Net.WebSockets;
using System.Text;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;

namespace GrblPilot.Infrastructure;

/// <summary>WebSocket communication stream using <see cref="ClientWebSocket"/> — no third-party deps.</summary>
public class WebSocketCommunicationStream : ICommunicationStream
{
    private ClientWebSocket? _webSocket;
    private readonly StringBuilder _input = new(1024);
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private volatile CommandState _state = CommandState.ACK;
    private volatile bool _isOpen;
    private CancellationTokenSource? _readCts;
    private Task? _readTask;

    public event EventHandler<string>? DataReceived;

    public WebSocketCommunicationStream(string url) { Url = url; }

    private string Url { get; }
    public string? LastError { get; private set; }

    // ---- ICommunicationStream ----

    public bool IsOpen => _isOpen;
    public int OutCount => 0;
    public StreamType Type => StreamType.WebSocket;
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

    public void WriteByte(byte data) => SendFrame(new[] { data }, 1, WebSocketMessageType.Binary);

    public void WriteBytes(byte[] bytes, int length)
    {
        if (length <= 0)
            return;

        byte[] copy = new byte[length];
        Array.Copy(bytes, 0, copy, 0, length);
        SendFrame(copy, length, WebSocketMessageType.Binary);
    }

    public void WriteCommand(string command)
    {
        _state = CommandState.AwaitAck;
        if (GrblConstants.IsRealTimeSingleChar(command))
            WriteByte((byte)command[0]);
        else
        {
            byte[] bytes = Encoding.UTF8.GetBytes(command + "\r");
            SendFrame(bytes, bytes.Length, WebSocketMessageType.Text);
        }
    }

    private void SendFrame(byte[] payload, int length, WebSocketMessageType messageType)
    {
        ClientWebSocket? ws = _webSocket;
        if (ws is null || ws.State != WebSocketState.Open)
            return;

        _sendLock.Wait();
        try
        {
            if (ws.State == WebSocketState.Open)
            {
                ws.SendAsync(new ArraySegment<byte>(payload, 0, length), messageType, true, CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public void PurgeQueue()
    {
        lock (_input) { _input.Clear(); }
    }

    // ---- connect / disconnect ----

    public async Task ConnectAsync(CancellationToken ct = default)
    {
        LastError = null;
        try
        {
            _webSocket = new ClientWebSocket();
            await _webSocket.ConnectAsync(new Uri(Url), ct);
            _isOpen = true;
            _readCts = new CancellationTokenSource();
            _readTask = Task.Run(() => ReadLoopAsync(_readCts.Token));
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            _webSocket?.Dispose();
            _webSocket = null;
        }
    }

    public void Close()
    {
        _isOpen = false;
        _readCts?.Cancel();
        try { _readTask?.Wait(TimeSpan.FromSeconds(2)); } catch { }
        if (_webSocket != null)
        {
            try
            {
                if (_webSocket.State == WebSocketState.Open)
                    _webSocket.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty, CancellationToken.None)
                        .Wait(TimeSpan.FromSeconds(3));
            }
            catch { }
            try { _webSocket.Dispose(); } catch { }
            _webSocket = null;
        }
    }

    public void Dispose()
    {
        Close();
        GC.SuppressFinalize(this);
    }

    // ---- private helpers ----

    private static int FindNewline(StringBuilder sb)
    {
        for (int i = 0; i < sb.Length; i++)
            if (sb[i] == '\n') return i;
        return -1;
    }

    private async Task ReadLoopAsync(CancellationToken ct)
    {
        var buffer = new byte[1024];
        while (!ct.IsCancellationRequested && _webSocket?.State == WebSocketState.Open)
        {
            WebSocketReceiveResult result;
            try { result = await _webSocket.ReceiveAsync(new ArraySegment<byte>(buffer), ct); }
            catch { break; }
            if (result.MessageType == WebSocketMessageType.Close) { _isOpen = false; break; }
            if (result.Count == 0) continue;

            lock (_input)
            {
                _input.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
                int pos;
                while ((pos = FindNewline(_input)) >= 0)
                {
                    string line = _input.ToString(0, pos);
                    if (line.EndsWith('\r')) line = line[..^1];
                    _input.Remove(0, pos + 1);
                    if (line.Length > 0)
                    {
                        _state = line == "ok" ? CommandState.ACK
                            : line.StartsWith("error") ? CommandState.NAK : CommandState.DataReceived;
                        DataReceived?.Invoke(this, line);
                    }
                }
            }
        }
        _isOpen = false;
    }
}
