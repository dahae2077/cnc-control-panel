/*
 * ToolpathGeometry.cs - part of ioSender Core library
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
/// Type of a toolpath segment, used to colour the path and to filter it.
/// </summary>
public enum ToolpathMoveType
{
    /// <summary>No movement.</summary>
    None,

    /// <summary>Cutting feed move (G1, G2, G3, G5, ...).</summary>
    Cut,

    /// <summary>Rapid positioning move (G0).</summary>
    Rapid,

    /// <summary>Retract move (canned cycle retraction).</summary>
    Retract
}

/// <summary>
/// An immutable, render-ready snapshot of a GCode program's toolpath.
/// <para>
/// Segments are stored in <b>program order</b> as flat arrays (not per-segment objects):
/// a job with hundreds of thousands of moves must not allocate an object — or raise a
/// collection-changed event — per move. Grouping by move type is done by the renderer
/// while it walks <see cref="Kinds"/>, and progress highlighting is a prefix of the
/// program-order array (see <see cref="ExecutedSegmentCount"/>).
/// </para>
/// </summary>
public sealed class ToolpathGeometry
{
    /// <summary>Floats per segment: x1, y1, z1, x2, y2, z2.</summary>
    public const int FloatsPerSegment = 6;

    private const int MoveTypeCount = 4;   // ToolpathMoveType: None, Cut, Rapid, Retract

    private readonly int[] _kindCounts = new int[MoveTypeCount];

    /// <summary>A geometry with no segments. <see cref="Bounds"/> is all zeroes.</summary>
    public static ToolpathGeometry Empty { get; } = CreateEmpty();

    /// <summary>Empty geometry whose bounds have been concluded to zero.</summary>
    private static ToolpathGeometry CreateEmpty()
    {
        var bounds = new GcodeBoundingBox();
        bounds.Conclude();
        return new ToolpathGeometry([], [], [], bounds);
    }

    public ToolpathGeometry(float[] segments, byte[] kinds, uint[] lineNumbers,
                            GcodeBoundingBox bounds, float[]? durations = null)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(kinds);
        ArgumentNullException.ThrowIfNull(lineNumbers);
        ArgumentNullException.ThrowIfNull(bounds);

        if (segments.Length != kinds.Length * FloatsPerSegment)
            throw new ArgumentException(
                $"Expected {kinds.Length * FloatsPerSegment} floats for {kinds.Length} segments, got {segments.Length}.",
                nameof(segments));

        if (lineNumbers.Length != kinds.Length)
            throw new ArgumentException(
                $"Expected {kinds.Length} line numbers for {kinds.Length} segments, got {lineNumbers.Length}.",
                nameof(lineNumbers));

        if (durations is not null && durations.Length != kinds.Length)
            throw new ArgumentException(
                $"Expected {kinds.Length} durations for {kinds.Length} segments, got {durations.Length}.",
                nameof(durations));

        Segments = segments;
        Kinds = kinds;
        LineNumbers = lineNumbers;
        Bounds = bounds;

        // A geometry built without them simply has no timing, and the tool marker then jumps
        // from move to move as the controller's acknowledgements arrive.
        Durations = durations ?? new float[kinds.Length];

        foreach (byte kind in kinds)
        {
            if (kind < MoveTypeCount)
                _kindCounts[kind]++;
        }
    }

    /// <summary>Flat vertex buffer in program order, 6 floats per segment.</summary>
    public float[] Segments { get; }

    /// <summary>Per-segment <see cref="ToolpathMoveType"/> as a byte, parallel to <see cref="Segments"/>.</summary>
    public byte[] Kinds { get; }

    /// <summary>
    /// Source line number of each segment, ascending in program order. The renderer uses
    /// this to highlight the part of the path the controller has already executed.
    /// </summary>
    public uint[] LineNumbers { get; }

    /// <summary>
    /// Estimated seconds each segment takes, parallel to <see cref="Kinds"/>; 0 when unknown.
    /// </summary>
    /// <remarks>
    /// Distance over the programmed feed rate. The viewer uses it to show the tool travelling
    /// along the move it has already sent instead of standing still until the controller
    /// acknowledges it, which on a slow move is seconds away.
    /// </remarks>
    public float[] Durations { get; }

    /// <summary>Estimated seconds for one segment; 0 when the timing is unknown.</summary>
    public double DurationOf(int index) =>
        index >= 0 && index < Durations.Length ? Durations[index] : 0d;

    /// <summary>Axis-aligned bounds of every emitted segment endpoint.</summary>
    public GcodeBoundingBox Bounds { get; }

    /// <summary>Number of line segments in <see cref="Segments"/>.</summary>
    public int SegmentCount => Kinds.Length;

    /// <summary>True when the program produced no drawable move.</summary>
    public bool IsEmpty => SegmentCount == 0;

    /// <summary>Number of segments of the given move type.</summary>
    public int CountOf(ToolpathMoveType moveType)
    {
        int index = (int)moveType;
        return index >= 0 && index < MoveTypeCount ? _kindCounts[index] : 0;
    }

    /// <summary>Start point of the segment at <paramref name="index"/>, in machine coordinates.</summary>
    public Point3D StartOf(int index) => new(
        Segments[index * FloatsPerSegment],
        Segments[index * FloatsPerSegment + 1],
        Segments[index * FloatsPerSegment + 2]);

    /// <summary>End point of the segment at <paramref name="index"/>, in machine coordinates.</summary>
    public Point3D EndOf(int index) => new(
        Segments[index * FloatsPerSegment + 3],
        Segments[index * FloatsPerSegment + 4],
        Segments[index * FloatsPerSegment + 5]);

    /// <summary>
    /// How many leading segments the controller has already executed when it is about to
    /// run <paramref name="lineNumber"/>. Segments are in program order and
    /// <see cref="LineNumbers"/> ascends, so this is a binary search.
    /// </summary>
    public int ExecutedSegmentCount(uint lineNumber)
    {
        int low = 0, high = SegmentCount;

        while (low < high)
        {
            int mid = (low + high) >> 1;
            if (LineNumbers[mid] <= lineNumber)
                low = mid + 1;
            else
                high = mid;
        }

        return low;
    }
}
