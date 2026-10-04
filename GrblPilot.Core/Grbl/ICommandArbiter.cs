/*
 * ICommandArbiter.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2025, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Serialises the commands that the controller answers with <c>ok</c>.
/// </summary>
/// <remarks>
/// <para>
/// A controller answers lines in the order it receives them, and every line-based command gets
/// exactly one <c>ok</c>. Nothing in that answer says which command it belongs to, so two
/// conversations on the link at once are ambiguous: a job streaming lines while the app reads the
/// settings counts the settings' <c>ok</c> as one of its own lines' and runs out of step
/// (docs/avalonia-app-review.md, finding D-7).
/// </para>
/// <para>
/// Holding this for as long as a command is outstanding makes the link's conversations strictly
/// sequential, which is what removes the ambiguity. Real-time bytes (<c>?</c>, feed hold, reset)
/// are deliberately not routed through it - they are urgent and never answer with <c>ok</c>.
/// </para>
/// </remarks>
public interface ICommandArbiter
{
    /// <summary>
    /// Wait for the link to be free, then hold it until the returned lease is disposed.
    /// </summary>
    Task<IDisposable> AcquireAsync(CancellationToken ct = default);
}
