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

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// The coordinate systems this emulator keeps apart, and the transforms between them.
/// </summary>
/// <remarks>
/// <para>
/// A program position lives in the active work coordinate system: it is what the GCode blocks
/// name, what arcs and splines are described in, and what the operator sees on the DRO. A
/// machine position is where the tool actually is after the work offset, G92 and tool length
/// are applied, and after the program frame is scaled (G51) and rotated (G68) about the centre
/// the G68 block named, in the plane that was active when it was read.
/// </para>
/// <para>
/// <c>machine = R(G68 plane, angle, centre) · S(scale) · program + workOffset + g92 + toolOffset</c>
/// </para>
/// <para>
/// The rotation is about the point G68 names in its plane's two axis words; a block that names
/// neither turns about the tool's current position, which is what machine controls do. Keeping the
/// two frames apart is what makes unspecified axes stay put, makes a work offset a translation of
/// the part instead of a step in the path, and lets the renderer hang a curve off the straight
/// moves around it.
/// </para>
/// </remarks>
public partial class GCodeEmulator
{
    /// <summary>Coordinate systems this emulator knows: G54 to G59.3.</summary>
    private const int CoordinateSystemCount = WorkCoordinateSystems.Count;

    /// <summary>
    /// Lathe mode the program last selected: G7 names X as a diameter, G8 as the radius. The
    /// emulator keeps working in the program's own numbers — this is what a consumer reads to decide
    /// which frame the path is drawn in (a lathe turns a diameter and is drawn as a radius).
    /// </summary>
    private LatheMode _latheMode = LatheMode.Disabled;

    /// <summary>Lathe mode the program last selected (G7 diameter / G8 radius / disabled).</summary>
    public LatheMode LatheMode => _latheMode;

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

    /// <summary>
    /// Centre a G68 rotation turns about, in program coordinates: the plane's two axes, in the
    /// order <see cref="PlaneExtensions.Axis0"/> and <see cref="PlaneExtensions.Axis1"/> name them.
    /// Zero until a G68 names one.
    /// </summary>
    private readonly double[] _rotationCentre = new double[2];

    /// <summary>Plane the active rotation turns in, captured when the G68 was read.</summary>
    private Plane _rotationPlane = Plane.XY;

    /// <summary>Cancel any active rotation and its centre (G69, G50, a fresh run).</summary>
    private void ClearRotation()
    {
        _rotation = 0d;
        _rotationPlane = Plane.XY;
        _rotationCentre[0] = 0d;
        _rotationCentre[1] = 0d;
    }

    /// <summary>
    /// G68: turn the program frame about a point of the active plane. The block names the centre in
    /// that plane's two axes; an axis it does not name keeps the tool's current program value, so
    /// with no words at all the frame turns about where the tool is (Haas and FANUC both define it
    /// that way).
    /// </summary>
    /// <remarks>
    /// The plane is captured here rather than read when the rotation is applied: G17/G18/G19 are
    /// modal, and a block after the G68 that selects another plane must not move the axis the
    /// rotation turns about. Rotating <c>(Axis0, Axis1)</c> as (x, y) is a right-handed turn about
    /// the plane's normal, which is the convention the XY case already had.
    /// </remarks>
    private void ApplyRotation(GCRotate cmd)
    {
        _rotation = cmd.R;
        _rotationPlane = _plane;

        int first = _rotationPlane.Axis0();
        int second = _rotationPlane.Axis1();

        double[] current = ProgramPosition();

        _rotationCentre[0] = cmd.AxisFlags.HasFlag(GCodeTokenHelper.AxisFlag[first])
            ? cmd.Values[first]
            : current[first];

        _rotationCentre[1] = cmd.AxisFlags.HasFlag(GCodeTokenHelper.AxisFlag[second])
            ? cmd.Values[second]
            : current[second];
    }

    /// <summary>
    /// Rotate the active plane of a position about G68's centre, in place.
    /// </summary>
    /// <remarks>
    /// The centre is named in program coordinates, so it is scaled with the frame the rotation is
    /// applied to - the rotation acts on the scaled position, and a centre left unscaled would
    /// drift as soon as G51 changed the scale.
    /// </remarks>
    private void RotateProgramFrame(double[] position, bool inverse)
    {
        double radians = _rotation * Math.PI / 180d;
        double sin = Math.Sin(radians);
        double cos = Math.Cos(radians);

        if (inverse)
            sin = -sin;

        int first = _rotationPlane.Axis0();
        int second = _rotationPlane.Axis1();

        double centreFirst = _rotationCentre[0] * _scaleFactors[first];
        double centreSecond = _rotationCentre[1] * _scaleFactors[second];

        double x = position[first] - centreFirst;
        double y = position[second] - centreSecond;

        position[first] = x * cos - y * sin + centreFirst;
        position[second] = x * sin + y * cos + centreSecond;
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
