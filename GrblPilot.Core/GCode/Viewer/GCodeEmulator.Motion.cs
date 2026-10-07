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

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

public partial class GCodeEmulator
{
    /// <summary>
    /// Process a straight motion token (G0, G1, G33, G38.x, G76).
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

    /// <summary>Current position as a point, for building the moves of a decomposed token.</summary>
    private Point3D MachinePosition() => new(_machinePos[0], _machinePos[1], _machinePos[2]);

    /// <summary>
    /// A copy of the current position in the active coordinate system. Arc and spline tokens
    /// describe their geometry in these coordinates, so curve subdivision starts here.
    /// </summary>
    private double[] ProgramPosition() => (double[])_programPos.Clone();
}
