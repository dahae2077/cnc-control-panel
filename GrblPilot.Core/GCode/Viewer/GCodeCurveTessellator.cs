/*
 * GCodeCurveTessellator.cs - part of ioSender Core library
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
/// Expands curved moves (arcs, splines) into straight points using the tessellation
/// helpers that already live on the token types.
/// </summary>
/// <remarks>
/// <see cref="IGCodeEmulator"/> deliberately emits one action per curved move and keeps the
/// original token, so that a renderer can subdivide it — this is that renderer-side step.
/// </remarks>
internal static class GCodeCurveTessellator
{
    /// <summary>
    /// Upper bound on the configured arc resolution. <see cref="IGCodeViewerConfig.ArcResolution"/>
    /// doubles as "points per full circle" (> 1) and "chord tolerance in machine units"
    /// (&lt;= 1); a pathological value would otherwise allocate an unbounded point list.
    /// </summary>
    private const double MaxResolution = 1000d;
    private const double MinResolution = 0.0001d;

    /// <summary>
    /// Try to expand <paramref name="action"/> into intermediate points.
    /// </summary>
    /// <param name="action">A move whose token is an arc or spline.</param>
    /// <param name="arcResolution">Viewer arc resolution setting.</param>
    /// <param name="points">
    /// The expanded points, starting at the action's start point and ending at the point the
    /// emulator resolved (so offsets, scaling and rotation stay applied).
    /// </param>
    /// <returns>
    /// <c>true</c> when the move was expanded into more than one point; <c>false</c> when the
    /// token type is not curved or produced nothing, in which case the caller draws a single
    /// straight segment to the action's end point.
    /// </returns>
    public static bool TryTessellate(RunAction action, double arcResolution, out List<Point3D> points)
    {
        points = [];

        // The tessellation helpers mutate this array as they walk the curve.
        double[] start = [action.Start.X, action.Start.Y, action.Start.Z];
        double resolution = Math.Clamp(arcResolution, MinResolution, MaxResolution);

        switch (action.Token)
        {
            case GCArc arc:
                points = arc.GeneratePoints(action.Plane, start, resolution, action.IsRelative);
                break;

            case GCCubicSpline cubic:
                points = cubic.GeneratePoints(start, resolution, action.IsRelative);
                break;

            case GCQuadraticSpline quadratic:
                points = quadratic.GeneratePoints(start, resolution, action.IsRelative);
                break;

            default:
                return false;
        }

        if (points.Count < 2)
            return false;

        points[0] = action.Start;
        points[^1] = action.End;

        return true;
    }
}
