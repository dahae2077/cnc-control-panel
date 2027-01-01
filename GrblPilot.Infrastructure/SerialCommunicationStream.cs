/*
 * SerialCommunicationStream.cs - part of ioSender Infrastructure library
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

using System.Globalization;
using System.IO.Ports;
using System.Text;
using GrblPilot.Core.Communication;
using GrblPilot.Core.Grbl;

namespace GrblPilot.Infrastructure;

/// <summary>
/// Serial-port communication stream implementing <see cref="ICommunicationStream"/>.
/// Ported from CNC Core SerialStream with Dispatcher / EventUtils.DoEvents removed.
/// </summary>
public class SerialCommunicationStream : ICommunicationStream
{
    private SerialPort? _serialPort;
    private readonly StringBuilder _input = new(CommsConstants.RxBufferSize);
    private volatile CommandState _state = CommandState.ACK;

    public event EventHandler<string>? DataReceived;

    /// <summary>
    /// Creates and opens the named serial port.
    /// </summary>
    /// <param name="portName">e.g. "COM3" or "COM3:115200,N,8,1"</param>
    /// <param name="baudRate">Default baud rate when not embedded in <paramref name="portName"/>.</param>
    public SerialCommunicationStream(string portName, int baudRate = 115200)
    {
        LastError = null;

        if (!portName.Contains(':'))
            portName += $":{baudRate},N,8,1";

        string[] parameter = portName[(portName.IndexOf(':') + 1)..].Split(',');

        // The parameter string comes from persisted settings and may still hold
        // the "COMn" placeholder, so validate the numeric fields instead of
        // letting int.Parse abort construction.
        if (parameter.Length < 4 ||
            !int.TryParse(parameter[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int baud) ||
            !int.TryParse(parameter[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int dataBits) ||
            !int.TryParse(parameter[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int stopBits))
        {
            LastError = $"Invalid serial port parameters: {portName}";
            return;
        }

        _serialPort = new SerialPort
        {
            PortName = portName[..portName.IndexOf(':')],
            BaudRate = baud,
            Parity = ParseParity(parameter[1]),
            DataBits = dataBits,
            StopBits = stopBits == 1 ? StopBits.One : StopBits.Two,
            ReceivedBytesThreshold = 1,
            ReadTimeout = 50,
            ReadBufferSize = CommsConstants.RxBufferSize,
            WriteBufferSize = CommsConstants.TxBufferSize
        };

        if (parameter.Length > 4)
        {
            switch (parameter[4])
            {
                case "P":
                    _serialPort.Handshake = Handshake.RequestToSend;
                    break;
                case "X":
                    _serialPort.Handshake = Handshake.XOnXOff;
                    break;
            }
        }

        try
        {
            _serialPort.Open();
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
        }

        if (_serialPort.IsOpen)
        {
            _serialPort.DtrEnable = true;
            PurgeQueue();
            _serialPort.DataReceived += SerialPort_DataReceived;

            if (parameter.Length > 5 && Enum.TryParse<Core.Communication.ResetMode>(parameter[5], true, out var resetMode))
            {
                switch (resetMode)
                {
                    case Core.Communication.ResetMode.RTS:
                        _serialPort.RtsEnable = true;
                        Thread.Sleep(5);
                        break;

                    case Core.Communication.ResetMode.DTR:
                        _serialPort.DtrEnable = false;
                        Thread.Sleep(5);
                        _serialPort.DtrEnable = true;
                        break;
                }
            }
        }
    }

    /// <summary>Last error that occurred, if any.</summary>
    public string? LastError { get; private set; }

    // ---- ICommunicationStream ----

    public bool IsOpen => _serialPort != null && _serialPort.IsOpen;
    public int OutCount => _serialPort?.BytesToWrite ?? 0;
    public StreamType Type => StreamType.Serial;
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
        if (_serialPort?.IsOpen == true)
            _serialPort.BaseStream.WriteByte(data);
    }

    public void WriteBytes(byte[] bytes, int length)
    {
        if (_serialPort?.IsOpen == true)
            _serialPort.BaseStream.Write(bytes, 0, length);
    }

    public void WriteCommand(string command)
    {
        _state = CommandState.AwaitAck;

        if (GrblConstants.IsRealTimeSingleChar(command))
        {
            WriteByte((byte)command[0]);
        }
        else
        {
            byte[] bytes = Encoding.UTF8.GetBytes(command + "\r");
            if (_serialPort?.IsOpen == true)
                _serialPort.BaseStream.Write(bytes, 0, bytes.Length);
        }
    }

    public void PurgeQueue()
    {
        // DiscardInBuffer/DiscardOutBuffer throw when the port is not open,
        // so mirror the guard used by WriteByte/WriteBytes/WriteCommand.
        if (_serialPort?.IsOpen == true)
        {
            _serialPort.DiscardInBuffer();
            _serialPort.DiscardOutBuffer();
        }

        lock (_input)
        {
            _input.Clear();
        }
    }

    // ---- IDisposable ----

    public void Dispose()
    {
        Close();
        GC.SuppressFinalize(this);
    }

    // ---- helpers ----

    public void Close()
    {
        SerialPort? port = _serialPort;
        if (port == null)
            return;

        _serialPort = null;
        try
        {
            port.DataReceived -= SerialPort_DataReceived;
            if (port.IsOpen)
            {
                port.DtrEnable = false;
                port.RtsEnable = false;
                port.DiscardInBuffer();
                port.DiscardOutBuffer();
                Thread.Sleep(100);
                port.Close();
            }
        }
        catch { }
        finally
        {
            try { port.Dispose(); } catch { }
        }
    }

    private static Parity ParseParity(string parity)
    {
        return parity switch
        {
            "E" => Parity.Even,
            "O" => Parity.Odd,
            "M" => Parity.Mark,
            "S" => Parity.Space,
            _ => Parity.None
        };
    }

    private static int FindNewline(StringBuilder sb)
    {
        for (int i = 0; i < sb.Length; i++)
            if (sb[i] == '\n')
                return i;
        return -1;
    }

    private void SerialPort_DataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        if (_serialPort == null) return;

        string data;
        try
        {
            data = _serialPort.ReadExisting();
        }
        catch
        {
            return;
        }

        List<string>? lines = null;
        lock (_input)
        {
            _input.Append(data);

            int pos;
            while ((pos = FindNewline(_input)) >= 0)
            {
                string line = _input.ToString(0, pos);
                // strip trailing \r if present
                if (line.EndsWith('\r'))
                    line = line[..^1];
                _input.Remove(0, pos + 1);

                if (line.Length > 0)
                {
                    _state = line == "ok"
                        ? CommandState.ACK
                        : line.StartsWith("error")
                            ? CommandState.NAK
                            : CommandState.DataReceived;

                    (lines ??= []).Add(line);
                }
            }
        }

        if (lines is not null)
        {
            foreach (string line in lines)
                DataReceived?.Invoke(this, line);
        }
    }
}

/// <summary>
/// Shared buffer-size constants (mirrors original Comms.RXBUFFERSIZE / TXBUFFERSIZE).
/// </summary>
internal static class CommsConstants
{
    internal const int TxBufferSize = 4096;
    public const int RxBufferSize = 1024;
}
