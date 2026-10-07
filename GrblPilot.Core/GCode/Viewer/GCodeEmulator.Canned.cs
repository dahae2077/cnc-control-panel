/*
 * GCodeEmulator.Canned.cs - part of ioSender Core library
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
    /// Decompose a canned drill cycle (G73, G81–G89) into individual
    /// rapid, cut, and retract <see cref="RunAction"/> moves.
    /// </summary>
    private IEnumerable<RunAction> ProcessCannedCycle(GCodeToken token)
    {
        if (token is not GCCannedDrill cycle)
            yield break;

        int linAxis = _plane.AxisLinear();
        int axis0 = _plane.Axis0();
        int axis1 = _plane.Axis1();

        // Extract parameters from the canned cycle token
        double r = cycle.R;
        double zTarget = cycle.Values[linAxis];
        double peckDepth = cycle.Q;        // G73/G83 peck
        double dwell = cycle.P;            // G82 dwell (seconds)
        int repetitions = (int)cycle.L;
        if (repetitions < 1) repetitions = 1;

        bool hasZ = cycle.AxisFlags.HasFlag((AxisFlags)(1 << linAxis));
        bool hasXY = cycle.AxisFlags.HasFlag(AxisFlags.X)
                  || cycle.AxisFlags.HasFlag(AxisFlags.Y);

        // Resolve R plane and Z target in absolute coordinates
        if (hasZ && _isRelative)
            zTarget = _machinePos[linAxis] + zTarget;

        if (_isRelative)
            r = _machinePos[linAxis] + r;

        // Save state before entering the cycle
        double[] savedPos = (double[])_machinePos.Clone();
        bool savedRelative = _isRelative;
        _isRelative = false; // work in absolute within the cycle

        double originalZ = savedPos[linAxis];

        for (int l = 0; l < repetitions; l++)
        {
            // 1. Rapid to XY hole position (at current Z)
            if (hasXY)
            {
                double[] xyVals = new double[9];
                AxisFlags xyFlags = AxisFlags.None;
                xyVals[axis0] = cycle.Values[axis0];
                xyVals[axis1] = cycle.Values[axis1];
                xyFlags |= (AxisFlags)(1 << axis0);
                xyFlags |= (AxisFlags)(1 << axis1);
                Point3D from = MachinePosition();
                SetEndPosition(xyVals, xyFlags);
                yield return MakeAction(Commands.G0, from);
            }

            // 2. Rapid to R plane
            {
                double[] rVals = new double[9];
                rVals[linAxis] = r;
                Point3D from = MachinePosition();
                SetEndPosition(rVals, (AxisFlags)(1 << linAxis));
                yield return MakeAction(Commands.G0, from);
            }

            // 3. Feed to Z depth (with peck if G73/G83)
            Commands cycleCmd = cycle.Command;
            if ((cycleCmd is Commands.G73 or Commands.G83) && peckDepth > 0)
            {
                foreach (var a in PeckDrillCycle(r, zTarget, peckDepth, linAxis))
                    yield return a;
            }
            else
            {
                double[] zVals = new double[9];
                zVals[linAxis] = zTarget;
                Point3D from = MachinePosition();
                SetEndPosition(zVals, (AxisFlags)(1 << linAxis));
                yield return MakeAction(Commands.G1, from);
            }

            // 4. Dwell (G82) — skipped for viewer (no motion)

            // 5. Retract
            {
                double retractZ = _retractOldZ ? originalZ : r;
                double[] retVals = new double[9];
                retVals[linAxis] = retractZ;
                Point3D from = MachinePosition();
                SetEndPosition(retVals, (AxisFlags)(1 << linAxis));
                var retAction = MakeAction(Commands.G0, from);
                retAction.IsRetract = true;
                yield return retAction;
            }
        }

        // Restore pre-cycle state
        _machinePos = savedPos;
        _isRelative = savedRelative;
    }

    /// <summary>Peck drilling sub-routine for G73/G83.</summary>
    private IEnumerable<RunAction> PeckDrillCycle(double r, double zTarget, double peck, int linAxis)
    {
        double currentZ = r;
        bool downward = zTarget < r;
        double retractAmount = peck * 0.3; // small retract between pecks

        while (downward ? currentZ > zTarget : currentZ < zTarget)
        {
            double nextZ = downward
                ? Math.Max(zTarget, currentZ - peck)
                : Math.Min(zTarget, currentZ + peck);

            // Feed to next depth
            double[] vals = new double[9];
            vals[linAxis] = nextZ;
            Point3D down = MachinePosition();
            SetEndPosition(vals, (AxisFlags)(1 << linAxis));
            yield return MakeAction(Commands.G1, down);
            currentZ = _machinePos[linAxis];

            // Retract slightly
            if (downward ? currentZ > zTarget : currentZ < zTarget)
            {
                double[] retVals = new double[9];
                retVals[linAxis] = currentZ + (downward ? retractAmount : -retractAmount);
                Point3D up = MachinePosition();
                SetEndPosition(retVals, (AxisFlags)(1 << linAxis));
                yield return MakeAction(Commands.G0, up);
                currentZ = _machinePos[linAxis];
            }
        }
    }

    /// <summary>
    /// Build a RunAction for a move that has just been applied to the machine position.
    /// </summary>
    /// <param name="command">Command that describes the move to the viewer.</param>
    /// <param name="from">
    /// Where the move started. The caller has to pass the position from before the move: these
    /// moves are produced in a loop, so the current machine position is already the destination
    /// (which used to leave every decomposed move with Start equal to End).
    /// </param>
    private RunAction MakeAction(Commands command, Point3D from)
    {
        return new RunAction
        {
            Start = from,
            End = new Point3D(_machinePos[0], _machinePos[1], _machinePos[2]),
            Token = new GCodeToken(command, 0, false),
            UnitFactor = _unitFactor,
            Feed = _feedrate,
            LineNumber = _action.LineNumber
        };
    }
}
