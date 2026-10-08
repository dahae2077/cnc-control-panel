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

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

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

    /// <summary>
    /// Programmed feed rate for the move, in program units per minute (0 when unknown).
    /// </summary>
    /// <remarks>
    /// Only used to estimate how long the move takes, which is what lets the viewer show the
    /// tool travelling instead of standing still while the controller works through it.
    /// </remarks>
    public double Feed;

    /// <summary>Rotation angle in degrees applied to XY plane.</summary>
    public double Rotation;

    /// <summary>
    /// Program-unit to millimetre factor in effect for this move (25.4 after G20, else 1).
    /// </summary>
    /// <remarks>
    /// GCode keeps everything in the units the program was written in; the viewer needs
    /// millimetres to match the rest of the UI (DRO, jog steps).
    /// </remarks>
    public double UnitFactor;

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
    /// <param name="arcResolution">
    /// How finely arcs and splines are subdivided: above 1 means points per full circle,
    /// 1 or below means a chord tolerance in program units.
    /// </param>
    /// <returns>
    /// Stream of resolved moves. Curved moves arrive as the straight moves they are made of,
    /// so consumers never have to reproduce the coordinate-system transforms themselves.
    /// </returns>
    IEnumerable<RunAction> Execute(IReadOnlyList<GCodeToken> tokens,
                                   double arcResolution = GCodeViewerConfig.DefaultArcResolution);

    /// <summary>
    /// Set the initial tool position before emulation begins.
    /// Typically (X=0, Y=0, Z=0) unless the machine has been homed.
    /// </summary>
    /// <remarks>The position survives the state reset that <see cref="Execute"/> performs.</remarks>
    void SetStartPosition(Point3D position);

    /// <summary>
    /// Store a work coordinate system offset read from the machine, so a program that selects it
    /// (1 for G54 through 9 for G59.3) is placed where it will actually be cut.
    /// </summary>
    /// <param name="coordinateSystem">1 for G54 through 9 for G59.3.</param>
    /// <param name="offset">Machine coordinates of that system's origin.</param>
    void SetWorkOffset(int coordinateSystem, Point3D offset);

    /// <summary>
    /// Store a tool's length offset, so a program's <c>G43 H…</c> applies the same length the
    /// operator's tool table holds.
    /// </summary>
    /// <param name="toolNumber">Tool number the program names with its H word.</param>
    /// <param name="length">Length offset in millimetres.</param>
    /// <remarks>
    /// The controller reports the offsets it holds but not the lengths of the tools in its table,
    /// so this is the only place a program's G43 can be resolved from. It outlives the state reset
    /// that <see cref="Execute"/> performs: it is table data, not run state.
    /// </remarks>
    void SetToolLength(int toolNumber, double length);

    /// <summary>
    /// Store the G92 offset the controller is already applying, so a program run after an
    /// operator zeroed the axes is placed where it will actually be cut.
    /// </summary>
    /// <param name="offset">Machine coordinates the program origin sits at.</param>
    /// <remarks>
    /// This is the offset in effect when the program starts, not the offset a G92 block in the
    /// program sets — those overwrite it as they are read, exactly as the controller would.
    /// It survives the state reset that <see cref="Execute"/> performs.
    /// </remarks>
    void SetG92Offset(Point3D offset);

    /// <summary>Current active work plane (G17/G18/G19).</summary>
    Plane Plane { get; }

    /// <summary>True when in incremental distance mode (G91).</summary>
    bool IsRelative { get; }

    /// <summary>
    /// The lathe mode the program last selected (G7 diameter / G8 radius / disabled).
    /// </summary>
    /// <remarks>
    /// In diameter mode X names the work's diameter, while the tool stands at its radius. A consumer
    /// that draws the path — a lathe's cross section — reads this and works at the radius, so a
    /// Ø20 shaft is drawn 20 across and not 40.
    /// </remarks>
    LatheMode LatheMode { get; }
}
