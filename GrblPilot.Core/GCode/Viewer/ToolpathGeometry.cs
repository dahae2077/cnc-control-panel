/*
 * ToolpathGeometry.cs - part of ioSender Core library
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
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
/// program-order array (<see cref="ToolpathProgress"/> turns the machine's reported
/// position into that prefix).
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
                            GcodeBoundingBox bounds, LatheMode latheMode = LatheMode.Disabled,
                            float[]? segmentSeconds = null)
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

        if (segmentSeconds is not null && segmentSeconds.Length != kinds.Length)
            throw new ArgumentException(
                $"Expected {kinds.Length} segment times for {kinds.Length} segments, got {segmentSeconds.Length}.",
                nameof(segmentSeconds));

        Segments = segments;
        Kinds = kinds;
        LineNumbers = lineNumbers;
        Bounds = bounds;
        LatheMode = latheMode;

        // A geometry built without times (hand-built in a test, or by a caller with no rate to charge
        // against) reads as an instant path rather than as a null to check at every read.
        SegmentSeconds = segmentSeconds ?? new float[kinds.Length];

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
    /// Source line number of each segment, ascending in program order — which line a segment came
    /// from, so a line-based view (the program listing) can be mapped onto the path.
    /// </summary>
    public uint[] LineNumbers { get; }

    /// <summary>
    /// How long each segment takes to run, in seconds, parallel to <see cref="Segments"/> — the
    /// simulation clock's weights (see <see cref="MoveTiming"/>). Zero for a geometry built without
    /// them.
    /// </summary>
    public float[] SegmentSeconds { get; }

    /// <summary>Axis-aligned bounds of every emitted segment endpoint.</summary>
    public GcodeBoundingBox Bounds { get; }

    /// <summary>
    /// The lathe mode the program ended in (G7 diameter / G8 radius / disabled).
    /// </summary>
    /// <remarks>
    /// X in a diameter program is the work's diameter while these segments are stored at the radius,
    /// which is what the builder has already done. A consumer matching a position the controller
    /// reported — the progress highlight and the tool marker — has to put that report in the same
    /// frame, or the machine reads as being off the path.
    /// </remarks>
    public LatheMode LatheMode { get; }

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

    /// <summary>How long the segment at <paramref name="index"/> takes to run, in seconds.</summary>
    public double SecondsOf(int index) => SegmentSeconds[index];
}
