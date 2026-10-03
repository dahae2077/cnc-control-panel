/*
 * IGCodeEmulator.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-21 / Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// A single resolved movement produced by the GCode emulator.
/// The emulator walks through GCode tokens and yields one
/// <see cref="RunAction"/> for each physical move, with absolute
/// start/end coordinates and metadata for the renderer.
/// </summary>
public struct RunAction
{
    /// <summary>Start position in absolute machine coordinates.</summary>
    public Point3D Start;

    /// <summary>End position in absolute machine coordinates.</summary>
    public Point3D End;

    /// <summary>The GCode token that caused this move (may be rewritten).</summary>
    public GCodeToken Token;

    /// <summary>True when this is a retract move from a canned cycle.</summary>
    public bool IsRetract;

    /// <summary>Rotation angle in degrees applied to XY plane.</summary>
    public double Rotation;

    /// <summary>Active work plane (G17/G18/G19) when this move was produced.</summary>
    /// <remarks>
    /// The renderer needs this to tessellate arcs and splines: the geometry of those
    /// moves lives in the active plane, which is modal state owned by the emulator.
    /// </remarks>
    public Plane Plane;

    /// <summary>True when incremental distance mode (G91) was active for this move.</summary>
    /// <remarks>Arcs and splines are programmed relative to the previous block in G91 mode.</remarks>
    public bool IsRelative;

    /// <summary>Source line number in the GCode file.</summary>
    public uint LineNumber;
}

/// <summary>
/// Walks a list of parsed GCode tokens and resolves them into
/// a flat stream of absolute-coordinate <see cref="RunAction"/> moves.
/// </summary>
public interface IGCodeEmulator
{
    /// <summary>
    /// Execute the emulation over a list of tokens.
    /// </summary>
    /// <param name="tokens">Parsed GCode tokens from the parser.</param>
    /// <returns>Stream of resolved moves.</returns>
    IEnumerable<RunAction> Execute(IReadOnlyList<GCodeToken> tokens);

    /// <summary>
    /// Set the initial tool position before emulation begins.
    /// Typically (X=0, Y=0, Z=0) unless the machine has been homed.
    /// </summary>
    void SetStartPosition(Point3D position);

    /// <summary>Current active work plane (G17/G18/G19).</summary>
    Plane Plane { get; }

    /// <summary>True when in incremental distance mode (G91).</summary>
    bool IsRelative { get; }
}
