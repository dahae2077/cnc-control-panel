/*
 * GCodeEmulator.Motion.cs - part of ioSender Core library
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

using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;

namespace GrblPilot.Core.GCode.Viewer;

public partial class GCodeEmulator
{
    /// <summary>
    /// Process a motion token (G0, G1, G2, G3, G5, G5.1, G33, G38.x, G76).
    /// Updates _machinePos and _action.
    /// </summary>
    private void ProcessMotion(GCodeToken token)
    {
        switch (token.Command)
        {
            case Commands.G0:
            case Commands.G1:
            case Commands.G38_2 or Commands.G38_3
                 or Commands.G38_4 or Commands.G38_5:
                if (token is GCAxisCommand9 motion)
                    SetEndPosition(motion.Values, motion.AxisFlags);
                break;

            case Commands.G2:
            case Commands.G3:
                if (token is GCArc arc)
                {
                    ResolveArcEndpoint(arc);
                    // Keep the original arc token so the renderer can tessellate it
                    _action.Token = token;
                }
                break;

            case Commands.G5:
                if (token is GCCubicSpline spline)
                {
                    SetEndPosition(spline.Values, spline.AxisFlags);
                    _action.Token = token;
                }
                break;

            case Commands.G5_1:
                if (token is GCQuadraticSpline qspline)
                {
                    SetEndPosition(qspline.Values, qspline.AxisFlags);
                    _action.Token = token;
                }
                break;

            case Commands.G33:
                if (token is GCThreadingMotion thr)
                    SetEndPosition(thr.Values, thr.AxisFlags);
                break;

            case Commands.G76:
                if (token is GCThreadingMotion th)
                    SetEndPosition(th.Values, th.AxisFlags);
                break;
        }

        _action.End = new Point3D(_machinePos[0], _machinePos[1], _machinePos[2]);
    }

    /// <summary>
    /// Compute the new absolute machine position from axis values and flags,
    /// respecting G90/G91, offsets, G92, tool offsets, scaling, and rotation.
    /// </summary>
    private void SetEndPosition(double[] values, AxisFlags axisFlags)
    {
        double[] target = new double[9];
        for (int i = 0; i < 9; i++)
        {
            AxisFlags flag = GCodeTokenHelper.AxisFlag[i];

            if (axisFlags.HasFlag(flag))
            {
                if (_isRelative)
                    target[i] = _machinePos[i] + values[i];
                else
                    target[i] = values[i];
            }
            else
            {
                target[i] = _machinePos[i];
            }
        }

        // Apply rotation to XY plane if needed
        if (_rotation != 0 && (axisFlags.HasFlag(AxisFlags.X) || axisFlags.HasFlag(AxisFlags.Y)))
        {
            double cos = Math.Cos(_rotation * Math.PI / 180.0);
            double sin = Math.Sin(_rotation * Math.PI / 180.0);
            double dx = target[0] - _machinePos[0];
            double dy = target[1] - _machinePos[1];
            target[0] = _machinePos[0] + dx * cos - dy * sin;
            target[1] = _machinePos[1] + dx * sin + dy * cos;
        }

        // Apply scaling
        for (int i = 0; i < 9; i++)
        {
            if (_scaleFactors[i] != 1)
                target[i] = _machinePos[i] + (target[i] - _machinePos[i]) * _scaleFactors[i];
        }

        // Apply coordinate system offset, G92, tool offset
        for (int i = 0; i < 9; i++)
        {
            _machinePos[i] = target[i] + _offsets[i] + _g92Offsets[i] + _toolOffsets[i];
        }
    }

    /// <summary>
    /// Resolve the endpoint of an arc token.
    /// For G2/G3 the arc token is passed through to the renderer;
    /// we only compute the final endpoint position.
    /// </summary>
    private void ResolveArcEndpoint(GCArc arc)
    {
        AxisFlags flags = arc.AxisFlags;
        double[] vals = arc.Values;

        for (int i = 0; i < 3; i++)
        {
            AxisFlags flag = GCodeTokenHelper.AxisFlag[i];
            if (flags.HasFlag(flag))
            {
                if (_isRelative)
                    _machinePos[i] += vals[i];
                else
                    _machinePos[i] = vals[i];
            }
        }

        // Apply offsets
        for (int i = 0; i < 3; i++)
            _machinePos[i] += _offsets[i] + _g92Offsets[i] + _toolOffsets[i];
    }
}
