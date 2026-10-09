/*
 * ToolpathTimeline.cs - part of ioSender Core library
 *
 * Where the tool stands at a given moment of a simulated run: the path weighted by how long each of
 * its moves takes, so the viewer can play the program through without the machine.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2026, Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// One moment of a simulated run: where the tool stands, how much of the path is behind it, and the
/// program line it is on.
/// </summary>
/// <param name="ExecutedSegments">Segments that have run out — the highlight, the same count
/// <see cref="ToolpathProgress"/> reports for a machine.</param>
/// <param name="Position">Where the tool stands, in machine coordinates.</param>
/// <param name="Seconds">The moment, in seconds from the start of the program (clamped to the run).</param>
/// <param name="AtEnd">True when the whole path has run.</param>
public readonly record struct ToolpathCursor(int ExecutedSegments, Point3D Position, double Seconds,
                                             bool AtEnd);

/// <summary>
/// How long the loaded path takes to run, and where the tool stands at any moment of it.
/// </summary>
/// <remarks>
/// <para>
/// The weights are the per-segment times the geometry carries (<see cref="ToolpathGeometry.SegmentSeconds"/>,
/// charged by <see cref="MoveTiming"/> as the path was built), summed into a running total so a moment can
/// be looked up with a binary search. This is what the viewer's simulation clock plays: without the
/// machine, the tool travels the path at the pace the program <em>describes</em>.
/// </para>
/// <para>
/// A segment that takes no time (a geometry built without times) is treated as running out instantly, so
/// what is left is the same rule the machine's progress uses: a segment the tool is part way along is not
/// one of the ones behind it.
/// </para>
/// </remarks>
public sealed class ToolpathTimeline
{
    /// <summary>A timeline over no path: nothing runs, the tool never moves.</summary>
    public static ToolpathTimeline Empty { get; } = new(ToolpathGeometry.Empty);

    private readonly ToolpathGeometry _geometry;

    /// <summary>Running total of the time each segment ends at: <c>_end[i]</c> is the end of segment i.</summary>
    private readonly double[] _endSeconds;

    /// <param name="geometry">The path whose segments are to be played.</param>
    public ToolpathTimeline(ToolpathGeometry geometry)
    {
        _geometry = geometry ?? throw new ArgumentNullException(nameof(geometry));

        int count = geometry.SegmentCount;
        _endSeconds = new double[count];

        double total = 0d;

        for (int index = 0; index < count; index++)
        {
            double seconds = geometry.SecondsOf(index);

            // A negative time (hand-built geometry) reads as none, like an instant move.
            total += seconds > 0d ? seconds : 0d;
            _endSeconds[index] = total;
        }

        TotalSeconds = total;
    }

    /// <summary>Number of segments the timeline covers.</summary>
    public int SegmentCount => _geometry.SegmentCount;

    /// <summary>True when there is no path to run.</summary>
    public bool IsEmpty => _geometry.IsEmpty;

    /// <summary>How long the whole path takes to run, in seconds.</summary>
    public double TotalSeconds { get; }

    /// <summary>
    /// Where the tool stands at <paramref name="seconds"/> into the run. A time outside the run is
    /// clamped to it, so a caller can hand over a value straight off a slider.
    /// </summary>
    public ToolpathCursor At(double seconds)
    {
        if (IsEmpty)
            return new ToolpathCursor(0, new Point3D(0d, 0d, 0d), 0d, AtEnd: false);

        int count = SegmentCount;

        if (TotalSeconds <= 0d)
        {
            // Every move is instantaneous: nothing to interpolate — the run is over as soon as it begins.
            bool run = seconds > 0d;
            double at = run ? TotalSeconds : 0d;

            return run
                ? new ToolpathCursor(count, _geometry.EndOf(count - 1), at, AtEnd: true)
                : new ToolpathCursor(0, _geometry.StartOf(0), 0d, AtEnd: false);
        }

        double clamped = Math.Clamp(seconds, 0d, TotalSeconds);

        if (clamped <= 0d)
            return new ToolpathCursor(0, _geometry.StartOf(0), 0d, AtEnd: false);

        if (clamped >= TotalSeconds)
            return new ToolpathCursor(count, _geometry.EndOf(count - 1), TotalSeconds, AtEnd: true);

        int segment = SegmentStartingAfter(clamped);

        // The time this segment began, and how far into it the moment is.
        double began = _endSeconds[segment] - SegmentSeconds(segment);
        double span = _endSeconds[segment] - began;
        double fraction = span > 0d ? (clamped - began) / span : 0d;

        Point3D position = ToolpathMotion.PositionOnSegment(
            _geometry.StartOf(segment), _geometry.EndOf(segment), fraction);

        // The segment the tool is part way along is not behind it — the same rule the machine's progress
        // uses, so the highlight reads the same whether it follows a machine or this clock.
        return new ToolpathCursor(segment, position, clamped, AtEnd: false);
    }

    /// <summary>
    /// The program line the run has reached when <paramref name="executedSegments"/> are behind it.
    /// </summary>
    /// <param name="executedSegments">Segments that have run out.</param>
    /// <remarks>
    /// The same derivation <c>ViewerFollow</c> uses for a machine, so the listing shows the same line
    /// whether it follows the machine or the simulation: the line under the tool once the path has begun,
    /// and one past the last move once it has all run.
    /// </remarks>
    public int LineAt(int executedSegments)
    {
        if (IsEmpty)
            return 0;

        return executedSegments >= SegmentCount
            ? (int)_geometry.LineNumbers[^1] + 1
            : (int)_geometry.LineNumbers[Math.Max(0, executedSegments)];
    }

    /// <summary>The per-segment time at <paramref name="index"/>, read as none when negative.</summary>
    private double SegmentSeconds(int index)
    {
        double seconds = _geometry.SecondsOf(index);
        return seconds > 0d ? seconds : 0d;
    }

    /// <summary>
    /// Index of the first segment that ends after <paramref name="seconds"/> — the segment the moment is
    /// part way along. A run of segments that take no time is skipped, so the answer is always a segment
    /// with somewhere to interpolate.
    /// </summary>
    private int SegmentStartingAfter(double seconds)
    {
        int low = 0;
        int high = SegmentCount - 1;

        while (low < high)
        {
            int middle = (low + high) / 2;

            if (_endSeconds[middle] > seconds)
                high = middle;
            else
                low = middle + 1;
        }

        return low;
    }
}
