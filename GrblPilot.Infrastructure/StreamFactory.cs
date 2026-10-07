/*
 * IStreamFactory.cs / StreamFactory.cs - part of ioSender Infrastructure library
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

using GrblPilot.Core.Communication;

namespace GrblPilot.Infrastructure;

/// <summary>
/// Factory interface for creating communication streams.
/// </summary>
public interface IStreamFactory
{
    ICommunicationStream CreateSerial(string portName, int baudRate = 115200);
    ICommunicationStream CreateTelnet(string host, int port = 23);
    ICommunicationStream CreateTcp(string host, int port = 5000);

    /// <summary>Creates a WebSocket stream from a full <c>ws://</c> / <c>wss://</c> URL.</summary>
    ICommunicationStream CreateWebSocket(string url);
}

/// <summary>
/// Default factory that produces concrete stream implementations.
/// </summary>
public class StreamFactory : IStreamFactory
{
    public ICommunicationStream CreateSerial(string portName, int baudRate = 115200)
        => new SerialCommunicationStream(portName, baudRate);

    public ICommunicationStream CreateTelnet(string host, int port = 23)
        => new TelnetCommunicationStream(host, port);

    public ICommunicationStream CreateTcp(string host, int port = 5000)
    {
        var stream = new TelnetCommunicationStream(host, port);
        stream.Type = StreamType.Tcp;
        return stream;
    }

    public ICommunicationStream CreateWebSocket(string url) => new WebSocketCommunicationStream(url);
}
