/*
 * ToolpathSlice.cs - part of ioSender Core library
 *
 * How much of the toolpath is drawn: everything on one side of a plane, so what a step hides can be
 * read.
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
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

using System.Numerics;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// A plane the toolpath is cut by, and which side of it is drawn — the viewer's slice: what a step or a
/// wall hides is only readable once the path in front of it is out of the way.
/// </summary>
/// <remarks>
/// <para>
/// The plane is axis-aligned and stands at a machine coordinate on that axis
/// (<see cref="Position"/>, axis 0 = X, 1 = Y, 2 = Z), which is the shape an operator drives with one
/// slider and reads off the DRO.
/// </para>
/// <para>
/// A move that crosses the plane is <b>cut</b> at it rather than dropped whole: dropping it would leave
/// the path ending short of the plane, which reads as a move the program does not make. Cutting costs
/// one interpolation and keeps the drawing honest about where the moves stop.
/// </para>
/// </remarks>
public readonly record struct ToolpathSlice(bool Enabled, int Axis, double Position, bool KeepAbove)
{
    /// <summary>No slice: everything is drawn, which is how the viewer opens.</summary>
    public static ToolpathSlice None { get; } = new(false, 2, 0d, true);

    /// <summary>True when nothing is being cut away.</summary>
    public bool IsNone => !Enabled;

    /// <summary>
    /// The part of a move the slice keeps, or false when none of it is on the side kept.
    /// </summary>
    /// <param name="start">Start of the move, in machine coordinates.</param>
    /// <param name="end">End of the move, in machine coordinates.</param>
    /// <param name="from">The kept part's start; the move's own start when it is not cut.</param>
    /// <param name="to">The kept part's end; the move's own end when it is not cut.</param>
    public bool Clip(Vector3 start, Vector3 end, out Vector3 from, out Vector3 to)
    {
        from = start;
        to = end;

        if (!Enabled)
            return true;

        double a = At(start);
        double b = At(end);

        bool keepStart = (a >= Position) == KeepAbove;
        bool keepEnd = (b >= Position) == KeepAbove;

        if (!keepStart && !keepEnd)
            return false;

        if (keepStart && keepEnd)
            return true;

        // Exactly one end is on the kept side, so the move is cut where it crosses the plane. A move with
        // no extent along the axis cannot cross it (one end would be kept, the other not), which is why
        // the span is known to be non-zero here.
        float t = (float)((Position - a) / (b - a));

        var crossing = new Vector3(
            start.X + (end.X - start.X) * t,
            start.Y + (end.Y - start.Y) * t,
            start.Z + (end.Z - start.Z) * t);

        if (keepStart)
            to = crossing;
        else
            from = crossing;

        return true;
    }

    /// <summary>Where a point stands on the plane's axis, in machine coordinates.</summary>
    private double At(Vector3 point) => Axis switch
    {
        0 => point.X,
        1 => point.Y,
        _ => point.Z
    };
}
