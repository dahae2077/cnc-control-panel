/*
 * GCodeEmulator.Coordinates.cs - part of ioSender Core library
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
/// The coordinate systems this emulator keeps apart, and the transforms between them.
/// </summary>
/// <remarks>
/// <para>
/// A program position lives in the active work coordinate system: it is what the GCode blocks
/// name, what arcs and splines are described in, and what the operator sees on the DRO. A
/// machine position is where the tool actually is after the work offset, G92 and tool length
/// are applied, and after the program frame is scaled (G51) and rotated (G68) about the
/// program origin.
/// </para>
/// <para>
/// <c>machine = R(rotation) · S(scale) · program + workOffset + g92 + toolOffset</c>
/// </para>
/// <para>
/// The rotation is about the program origin, which is the reference point this emulator has:
/// G68's centre (X/Y words) is not modelled. Keeping the two frames apart is what makes
/// unspecified axes stay put, makes a work offset a translation of the part instead of a step
/// in the path, and lets the renderer hang a curve off the straight moves around it.
/// </para>
/// </remarks>
public partial class GCodeEmulator
{
    /// <summary>Coordinate systems this emulator knows: G54 to G59.</summary>
    private const int CoordinateSystemCount = 6;

    /// <summary>
    /// Recompute the machine position from the program position.
    /// </summary>
    private void UpdateMachinePosition()
    {
        for (int i = 0; i < 9; i++)
            _machinePos[i] = _programPos[i] * _scaleFactors[i];

        if (_rotation != 0d)
            RotateProgramFrame(_machinePos, inverse: false);

        for (int i = 0; i < 9; i++)
            _machinePos[i] += _offsets[i] + _g92Offsets[i] + _toolOffsets[i];
    }

    /// <summary>
    /// Recompute the program position from the machine position, i.e. the inverse of
    /// <see cref="UpdateMachinePosition"/>. Used when the frame changes but the tool does not
    /// move: selecting another work coordinate system, or seeding a start position.
    /// </summary>
    private void UpdateProgramPosition()
    {
        for (int i = 0; i < 9; i++)
            _programPos[i] = _machinePos[i] - _offsets[i] - _g92Offsets[i] - _toolOffsets[i];

        if (_rotation != 0d)
            RotateProgramFrame(_programPos, inverse: true);

        for (int i = 0; i < 9; i++)
        {
            if (Math.Abs(_scaleFactors[i]) > 1e-12d)
                _programPos[i] /= _scaleFactors[i];
        }
    }

    /// <summary>Rotate the XY plane of a position about the program origin, in place.</summary>
    private void RotateProgramFrame(double[] position, bool inverse)
    {
        double radians = _rotation * Math.PI / 180d;
        double sin = Math.Sin(radians);
        double cos = Math.Cos(radians);

        if (inverse)
            sin = -sin;

        double x = position[0];
        double y = position[1];

        position[0] = x * cos - y * sin;
        position[1] = x * sin + y * cos;
    }

    /// <summary>
    /// Apply the axis words of a move to the program position and resolve the machine position
    /// it ends at. Axes the block does not mention keep their program value.
    /// </summary>
    /// <param name="values">Axis values from the block.</param>
    /// <param name="axisFlags">Which axes the block programs.</param>
    private void SetEndPosition(double[] values, AxisFlags axisFlags)
    {
        for (int i = 0; i < 9; i++)
        {
            if (!axisFlags.HasFlag(GCodeTokenHelper.AxisFlag[i]))
                continue;

            _programPos[i] = _isRelative ? _programPos[i] + values[i] : values[i];
        }

        UpdateMachinePosition();
    }

    /// <summary>
    /// Select a work coordinate system (G54 = 1 … G59 = 6). The tool does not move: the program
    /// position is re-expressed in the new system, which is what the operator sees on the DRO.
    /// </summary>
    private void SelectCoordinateSystem(int coordinateSystem)
    {
        if (coordinateSystem < 1 || coordinateSystem > CoordinateSystemCount)
            return;

        _activeCoordinateSystem = coordinateSystem;
        LoadActiveWorkOffset();
        UpdateProgramPosition();
    }

    /// <summary>Copy the selected coordinate system's offset into the active offset.</summary>
    private void LoadActiveWorkOffset()
    {
        Point3D offset = _workOffsets[_activeCoordinateSystem];

        for (int i = 0; i < 9; i++)
            _offsets[i] = 0d;

        _offsets[0] = offset.X;
        _offsets[1] = offset.Y;
        _offsets[2] = offset.Z;
    }
}
