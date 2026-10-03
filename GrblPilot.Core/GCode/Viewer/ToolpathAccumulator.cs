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

using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Viewer;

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
    private readonly double _minDistanceSquared;

    private Point3D _point0;
    private ToolpathMoveType _lastType = ToolpathMoveType.None;

    /// <param name="minDistance">
    /// Minimum spacing between kept cutting points in machine units. Zero or negative
    /// disables the filter.
    /// </param>
    public ToolpathAccumulator(double minDistance)
    {
        _minDistanceSquared = minDistance > 0d ? minDistance * minDistance : 0d;
    }

    /// <summary>Append a move that ends at <paramref name="point"/>.</summary>
    public void AddMove(Point3D point, uint lineNumber, ToolpathMoveType moveType)
    {
        if (IsTooCloseToLastKeptCut(point))
            return;

        AddSegment(_point0, point, moveType, lineNumber);

        _point0 = point;
        _lastType = moveType;
    }

    /// <summary>Freeze the collected moves into an immutable snapshot.</summary>
    public ToolpathGeometry ToGeometry()
    {
        _bounds.Conclude();
        return new ToolpathGeometry(
            _segments.ToArray(), _kinds.ToArray(), _lineNumbers.ToArray(), _bounds);
    }

    /// <summary>
    /// Cutting moves below the configured spacing are dropped so a program that emits
    /// thousands of near-identical points does not flood the renderer. Only applies while
    /// already cutting, matching the legacy viewer.
    /// </summary>
    private bool IsTooCloseToLastKeptCut(Point3D point)
    {
        if (_lastType != ToolpathMoveType.Cut || _minDistanceSquared <= 0d)
            return false;

        double dx = point.X - _point0.X;
        double dy = point.Y - _point0.Y;
        double dz = point.Z - _point0.Z;

        return dx * dx + dy * dy + dz * dz < _minDistanceSquared;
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
}
