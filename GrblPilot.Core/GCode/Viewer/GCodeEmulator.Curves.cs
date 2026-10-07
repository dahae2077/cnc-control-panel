/*
 * GCodeEmulator.Curves.cs - part of ioSender Core library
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

using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

public partial class GCodeEmulator
{
    /// <summary>
    /// Upper bound on the arc resolution. A pathological setting would otherwise ask for an
    /// unbounded number of points per curve.
    /// </summary>
    private const double MaxArcResolution = 1000d;

    /// <summary>Lower bound, in chord-tolerance mode (program units).</summary>
    private const double MinArcResolution = 0.0001d;

    /// <summary>
    /// Decompose a curved move (G2/G3, G5, G5.1) into the straight moves it is made of.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The curve is expanded in the active coordinate system and every point is then fed
    /// through <see cref="SetEndPosition"/>, the same code the straight moves use. That is the
    /// point of doing it here: work offsets, G68 rotation and G51 scaling are modal state this
    /// class owns, so a curve expanded anywhere else would place its points differently from
    /// the straight moves around it.
    /// </para>
    /// <para>
    /// Each generated move carries the line number of the curve's own block, so progress
    /// highlighting still maps back to the source line.
    /// </para>
    /// </remarks>
    private IEnumerable<RunAction> ProcessCurve(GCodeToken token, double arcResolution)
    {
        double resolution = Math.Clamp(arcResolution, MinArcResolution, MaxArcResolution);
        double[] start = ProgramPosition();

        // The expansion helpers append the last point themselves and mutate the start array.
        List<Point3D> points;
        switch (token)
        {
            case GCArc arc:
                points = arc.GeneratePoints(_plane, start, resolution, _isRelative);
                break;

            case GCCubicSpline cubic:
                points = cubic.GeneratePoints(start, resolution, _isRelative);
                break;

            case GCQuadraticSpline quadratic:
                points = quadratic.GeneratePoints(start, resolution, _isRelative);
                break;

            default:
                yield break;
        }

        bool savedRelative = _isRelative;
        _isRelative = false;   // the expanded points are absolute positions in the active system

        // points[0] is where the tool already is; emitting it would only add a zero-length move.
        for (int i = 1; i < points.Count; i++)
        {
            Point3D point = points[i];
            double[] values = new double[9];
            values[0] = point.X;
            values[1] = point.Y;
            values[2] = point.Z;

            Point3D from = MachinePosition();
            SetEndPosition(values, AxisFlags.X | AxisFlags.Y | AxisFlags.Z);

            yield return MakeAction(Commands.G1, from);
        }

        _isRelative = savedRelative;
    }
}
