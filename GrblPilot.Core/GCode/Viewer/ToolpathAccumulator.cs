/*
 * ToolpathAccumulator.cs - part of ioSender Core library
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

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

using GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Collects emulated moves into the flat arrays of a <see cref="ToolpathGeometry"/>.
/// <para>
/// Mirrors the point-building rules of the WPF viewer's <c>Renderer</c>:
/// <list type="bullet">
/// <item>rapid and retract moves are always kept as one segment each;</item>
/// <item>a cutting move closer to the previously kept point than
/// <see cref="IGCodeViewerConfig.MinDistance"/> is dropped (only while already cutting —
/// the first cut move after a rapid is always kept);</item>
/// <item>zero-length moves are never emitted.</item>
/// </list>
/// </para>
/// <para>
/// One instance is used per build, so this type is not thread-safe by design.
/// </para>
/// </summary>
internal sealed class ToolpathAccumulator
{
    private readonly List<float> _segments = [];
    private readonly List<byte> _kinds = [];
    private readonly List<uint> _lineNumbers = [];
    private readonly GcodeBoundingBox _bounds = new();

    /// <summary>Minimum spacing between kept cutting points, in millimetres.</summary>
    private readonly double _minDistance;

    /// <summary>Last kept point, in the units the program was written in.</summary>
    private Point3D _point0;

    private ToolpathMoveType _lastType = ToolpathMoveType.None;

    /// <param name="minDistance">
    /// Minimum spacing between kept cutting points, in millimetres (the viewer's display unit).
    /// Zero or negative disables the filter.
    /// </param>
    public ToolpathAccumulator(double minDistance)
    {
        _minDistance = minDistance > 0d ? minDistance : 0d;
    }

    /// <summary>Append a move that ends at <paramref name="point"/>.</summary>
    /// <param name="point">End of the move, in the units the program was written in.</param>
    /// <param name="lineNumber">Source line of the block that produced the move.</param>
    /// <param name="moveType">How the viewer colours the move.</param>
    /// <param name="unitFactor">
    /// Program-unit to millimetre factor (25.4 after G20); geometry is stored in millimetres so
    /// it matches every other length in the UI.
    /// </param>
    /// <param name="feedRate">
    /// Feed rate for the move in millimetres per minute, as the emulator reports it; 0 when the
    /// program never programmed one.
    /// </param>
    public void AddMove(Point3D point, uint lineNumber, ToolpathMoveType moveType,
                        double unitFactor = 1d)
    {
        if (IsTooCloseToLastKeptCut(point, unitFactor))
            return;

        AddSegment(Scale(_point0, unitFactor), Scale(point, unitFactor), moveType, lineNumber);

        _point0 = point;
        _lastType = moveType;
    }

    /// <summary>Freeze the collected moves into an immutable snapshot.</summary>
    /// <param name="latheMode">The lathe mode the program ended in, carried on the geometry so a
    /// consumer knows which frame X is in.</param>
    public ToolpathGeometry ToGeometry(LatheMode latheMode = LatheMode.Disabled)
    {
        _bounds.Conclude();
        return new ToolpathGeometry(
            _segments.ToArray(), _kinds.ToArray(), _lineNumbers.ToArray(), _bounds, latheMode);
    }

    /// <summary>
    /// Cutting moves below the configured spacing are dropped so a program that emits
    /// thousands of near-identical points does not flood the renderer. Only applies while
    /// already cutting, matching the legacy viewer.
    /// </summary>
    /// <remarks>
    /// The comparison happens in millimetres, like the setting itself, so an inch program
    /// behaves the same as the same program written in millimetres.
    /// </remarks>
    private bool IsTooCloseToLastKeptCut(Point3D point, double unitFactor)
    {
        if (_lastType != ToolpathMoveType.Cut || _minDistance <= 0d)
            return false;

        double threshold = _minDistance / (unitFactor > 0d ? unitFactor : 1d);
        double dx = point.X - _point0.X;
        double dy = point.Y - _point0.Y;
        double dz = point.Z - _point0.Z;

        return dx * dx + dy * dy + dz * dz < threshold * threshold;
    }

    private void AddSegment(Point3D start, Point3D end, ToolpathMoveType moveType, uint lineNumber)
    {
        if (start.X == end.X && start.Y == end.Y && start.Z == end.Z)
            return;

        _segments.Add((float)start.X);
        _segments.Add((float)start.Y);
        _segments.Add((float)start.Z);
        _segments.Add((float)end.X);
        _segments.Add((float)end.Y);
        _segments.Add((float)end.Z);

        _kinds.Add((byte)moveType);
        _lineNumbers.Add(lineNumber);

        _bounds.AddPoint(start);
        _bounds.AddPoint(end);
    }

    private static Point3D Scale(Point3D point, double unitFactor) => unitFactor == 1d
        ? point
        : new Point3D(point.X * unitFactor, point.Y * unitFactor, point.Z * unitFactor);
}
