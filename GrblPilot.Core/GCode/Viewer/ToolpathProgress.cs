/*
 * ToolpathProgress.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-05 / Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// How far along the toolpath the **machine** has got: the caller feeds it the position the
/// controller reported, and it says which segment is being run.
/// </summary>
/// <remarks>
/// <para>
/// The viewer's progress highlight follows the machine's coordinates, not the lines the sender has
/// had acknowledged. A controller acknowledges a block when it takes it into its planner, up to a
/// whole buffer ahead of the motion, so a line-based highlight runs ahead of the axes — and on a
/// short program the buffer swallows the whole program at once (see the simulator's
/// <c>PlanBufferSize</c>). The reported position cannot run ahead: it *is* where the machine is.
/// </para>
/// <para>
/// Reports arrive at the status polling rate (4 Hz by default) and can skip several segments on a
/// fast move, so <see cref="Advance"/> looks forward: it finds the first segment the reported point
/// lies on (within <see cref="Tolerance"/>, up to <see cref="Window"/> segments ahead) and walks on
/// through any following segments that share that point, which is what happens at a corner where a
/// move ends and the next one starts. Progress never goes backwards, and a position that is not on
/// the path at all (the operator jogged away, or the program is drawn in another frame) changes
/// nothing.
/// </para>
/// </remarks>
public sealed class ToolpathProgress
{
    /// <summary>How close to a segment a reported point must be to count as being on it, in mm.</summary>
    /// <remarks>
    /// Controllers report three decimals, and the geometry is stored as floats, so a small window
    /// is needed. It is far below the viewer's display resolution.
    /// </remarks>
    public const double DefaultTolerance = 0.05d;

    /// <summary>How many segments ahead one report may reach to catch up with the machine.</summary>
    private const int DefaultWindow = 256;

    private readonly ToolpathGeometry _geometry;
    private readonly int _window;

    /// <summary>Index of the segment the machine is on; equals the number of segments behind it.</summary>
    private int _current;

    public ToolpathProgress(ToolpathGeometry geometry)
        : this(geometry, DefaultTolerance)
    {
    }

    /// <param name="geometry">Toolpath the reported positions are compared against.</param>
    /// <param name="tolerance">How close to a segment a reported point must be, in mm.</param>
    /// <param name="window">How many segments ahead one report may reach.</param>
    public ToolpathProgress(ToolpathGeometry geometry, double tolerance, int window = DefaultWindow)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        _geometry = geometry;
        Tolerance = tolerance > 0d ? tolerance : DefaultTolerance;

        // A window smaller than one segment would make a report unable to move the highlight at all.
        _window = Math.Max(1, window);
    }

    /// <summary>How close to a segment a reported point must be to count as being on it.</summary>
    public double Tolerance { get; }

    /// <summary>
    /// True while the last reported position was on the path, false after a report that was not (the
    /// operator jogged away, or nothing has been reported yet).
    /// </summary>
    /// <remarks>
    /// Consumers that show progress by line use this to keep the last line they had instead of
    /// pretending the machine is nowhere.
    /// </remarks>
    public bool IsOnPath { get; private set; }

    /// <summary>
    /// Segments the machine has already finished. The segment the machine is on is not counted:
    /// the highlight shows what is behind the tool, not what is under it.
    /// </summary>
    public int ExecutedSegmentCount => _current;

    /// <summary>
    /// Take a reported machine position and move the progress up to it.
    /// </summary>
    /// <param name="machinePosition">Position the controller reported, in machine coordinates.</param>
    /// <returns>The new <see cref="ExecutedSegmentCount"/>.</returns>
    public int Advance(Point3D machinePosition)
    {
        int limit = Math.Min(_geometry.SegmentCount, _current + _window);
        int current = -1;

        for (int index = _current; index < limit; index++)
        {
            if (ToolpathMotion.DistanceToSegment(_geometry.StartOf(index), _geometry.EndOf(index),
                    machinePosition) <= Tolerance)
            {
                current = index;
                break;
            }
        }

        // Not on the path (a jog, or a program drawn in another frame): leave the progress where
        // it is rather than guessing.
        if (current < 0)
        {
            IsOnPath = false;
            return _current;
        }

        IsOnPath = true;

        // A corner is shared by the moves that meet there; standing on it means the moves that end
        // there are done, and the next one is the one being run.
        while (current + 1 < _geometry.SegmentCount
               && ToolpathMotion.DistanceToSegment(_geometry.StartOf(current + 1),
                       _geometry.EndOf(current + 1), machinePosition) <= Tolerance)
        {
            current++;
        }

        // Standing at the end of that move means it is finished; part way along it, the move is
        // still the one being run - which is what keeps the highlight behind the tool. Without the
        // first half of this rule the last move of a program would never be shown as executed.
        int executed = ToolpathMotion.Distance(_geometry.EndOf(current), machinePosition) <= Tolerance
            ? current + 1
            : current;

        // Progress only ever moves on: a report that lags behind (a re-cut over an earlier path)
        // must not pull the highlight backwards.
        if (executed > _current)
            _current = executed;

        return _current;
    }

    /// <summary>Back to the start of the path.</summary>
    public void Reset()
    {
        _current = 0;
        IsOnPath = false;
    }

    /// <summary>
    /// Moves the search cursor to <paramref name="segmentIndex"/> (clamped to the path length),
    /// e.g. when starting from the middle of a program.
    /// </summary>
    public void JumpToSegment(int segmentIndex)
    {
        _current = Math.Clamp(segmentIndex, 0, _geometry.SegmentCount);
        IsOnPath = false;
    }
}
