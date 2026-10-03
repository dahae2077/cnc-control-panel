/*
 * NullCommunicationStream.cs - part of ioSender Core library
 *
 * Placeholder communication stream for DI bootstrap.
 * Replaced by real stream at runtime via ICommunicationService.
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

namespace GrblPilot.Core.Communication;

/// <summary>
/// No-op communication stream that satisfies DI until a real connection is established.
/// All operations are safe no-ops; DataReceived is never raised.
/// </summary>
public sealed class NullCommunicationStream : ICommunicationStream
{
    public bool IsOpen => false;
    public int OutCount => 0;
    public StreamType Type => StreamType.Serial;
    public CommandState State { get; set; }

    public int ReadByte() => -1;
    public void WriteByte(byte data) { }
    public void WriteBytes(byte[] bytes, int length) { }
    public void WriteCommand(string command) { }
    public void PurgeQueue() { }

#pragma warning disable CS0067
    public event EventHandler<string>? DataReceived;
#pragma warning restore CS0067

    public void Dispose() { }
}
