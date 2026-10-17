/*
 * MachineStateView.cs - part of ioSender Core library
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

using GrblPilot.Core.Expressions;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Tokens;
using GrblPilot.Core.GCode.Viewer;
using ExpressionCoordinateSystem = GrblPilot.Core.Expressions.CoordinateSystem;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Machine;

/// <summary>
/// Presents <see cref="IMachineState"/> as the <see cref="IMachine"/> view the NGC expression
/// evaluator reads. Parameters such as <c>#5220</c> (the active coordinate system) or
/// <c>#5420</c> (its offset) come from here.
/// </summary>
/// <remarks>
/// Positions, the travel, the live feed rate and spindle speed, the overrides, the homing state, the
/// last probe result, the tool the controller has loaded (its number and the code it reported) and
/// the tool length offset it has in force come from <see cref="IMachineState"/>, which
/// <see cref="MachineModelUpdater"/> fills from the controller's reports; the coordinate systems
/// come from the offsets the controller reported. Lathe mode returns a neutral value: the parser
/// tracks that for itself while reading a program.
/// </remarks>
public sealed class MachineStateView : IMachine
{
    /// <summary>Coordinate systems a program can select: G54 to G59.3.</summary>
    private const int CoordinateSystemCount = WorkCoordinateSystems.Count;

    private readonly IMachineState _state;
    private readonly IWorkOffsetSource _workOffsets;

    public MachineStateView(IMachineState state, IWorkOffsetSource workOffsets)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _workOffsets = workOffsets ?? throw new ArgumentNullException(nameof(workOffsets));
    }

    /// <inheritdoc/>
    public int Line => 0;

    /// <summary>Active work coordinate system as NGC numbers it (1 = G54 … 9 = G59.3).</summary>
    public int CoordSystem => WorkCoordinateSystems.IndexOfMachineId(_state.ActiveCoordinateSystem.Id);

    /// <inheritdoc/>
    public MotionMode MotionMode => _state.MotionMode;

    /// <inheritdoc/>
    public FeedRateMode FeedRateMode => _state.FeedRateMode;

    /// <inheritdoc/>
    public DistanceMode DistanceMode => _state.DistanceMode;

    /// <inheritdoc/>
    public Plane Plane => _state.Plane;

    /// <inheritdoc/>
    public IJKMode IJKMode => _state.IJKMode;

    /// <inheritdoc/>
    public LatheMode LatheMode => LatheMode.Disabled;

    /// <inheritdoc/>
    public CoolantState CoolantState => _state.CoolantState;

    /// <inheritdoc/>
    public SpindleState SpindleState => _state.SpindleState;

    /// <inheritdoc/>
    /// <remarks>
    /// In force when the offset the controller reports is not zero: a status report does not say
    /// which G-code put an offset there, so the offset itself is the evidence (see
    /// <see cref="GetToolOffset"/>).
    /// </remarks>
    public ToolLengthOffset ToolLengthOffset =>
        HasToolOffset() ? ToolLengthOffset.Enable : ToolLengthOffset.Cancel;

    /// <inheritdoc/>
    public bool SpindleRpmMode => false;

    /// <inheritdoc/>
    public double SpindleRPM => _state.SpindleRPM;

    /// <inheritdoc/>
    public double Feedrate => _state.FeedRate;

    /// <inheritdoc/>
    public double FeedOverride => _state.FeedOverride;

    /// <inheritdoc/>
    public double SpindleOverride => _state.SpindleOverride;

    /// <inheritdoc/>
    public bool FeedHold => _state.FeedHold;

    /// <inheritdoc/>
    public Protocol.HomedState HomedState => _state.HomedState;

    /// <inheritdoc/>
    public int HomedAxes => _state.HomedAxes;

    /// <inheritdoc/>
    public bool ProbeSucceeded => _state.ProbeSucceeded;

    /// <inheritdoc/>
    public int Tool => _state.CurrentTool;

    /// <inheritdoc/>
    public bool RetractOldZ => false;

    /// <inheritdoc/>
    /// <remarks>
    /// The code the controller reported the loaded tool under: grblHAL's <c>T:</c> carries a name as
    /// well as a number, and <c>#&lt;_selected_tool&gt;</c> is the parameter that asks for it. Null
    /// while no tool is loaded — which the evaluator answers -1 with, LinuxCNC's "no tool".
    /// </remarks>
    public ToolInfo? SelectedTool =>
        string.IsNullOrEmpty(_state.ToolCode) ? null : new ToolInfo { Code = _state.ToolCode };

    /// <inheritdoc/>
    public bool IsImperial => _state.Units == Units.Imperial;

    /// <inheritdoc/>
    public bool G92Active
    {
        get
        {
            Point6D offset = _state.GetG92Offset();

            return offset.X != 0d || offset.Y != 0d || offset.Z != 0d
                || offset.A != 0d || offset.B != 0d || offset.C != 0d;
        }
    }

    /// <inheritdoc/>
    public double GetScaleFactor(int axis) => AxisOf(_state.GetScaleFactors(), axis, 1d);

    /// <summary>Machine position of an axis, as reported by the controller.</summary>
    public double GetPosition(int axis) => AxisOf(_state.MachinePosition, axis);

    /// <summary>Where the last probe stopped, one axis, as the controller reported it.</summary>
    public double GetProbePosition(int axis) => AxisOf(_state.ProbePosition, axis);

    /// <summary>G28 return position, as the controller reported it.</summary>
    public double GetG28Position(int axis) => AxisOf(_workOffsets.GetPredefinedPosition(1), axis);

    /// <summary>G30 return position, as the controller reported it.</summary>
    public double GetG30Position(int axis) => AxisOf(_workOffsets.GetPredefinedPosition(2), axis);

    /// <inheritdoc/>
    public double GetG92Offset(int axis) => AxisOf(_state.GetG92Offset(), axis);

    /// <inheritdoc/>
    public ExpressionCoordinateSystem GetCoordSystem(int index)
    {
        // An index, not a G-code number: the parameter numbers #5221..#5390 divide down to it
        // (0 is G54's X … 8 is G59.3's X). G54…G59.3 come from the offsets the controller reported
        // in its $# response; the other entries GrblHAL reports there are not coordinate systems
        // (G28/G30 are positions and G92 is an offset, so a program reading those goes through
        // GetG28Position / GetG30Position / GetG92Offset instead).
        int system = index + 1;

        var result = new ExpressionCoordinateSystem
        {
            Id = system,
            Code = WorkCoordinateSystems.CodeOf(system)
        };

        if (index < 0 || index >= CoordinateSystemCount)
            return result;

        Point6D offset = _workOffsets.GetOffset6D(system);

        // What the controller reported: X, Y, Z and the rotary A. Nothing is invented for the axes
        // a controller does not report, so a program reading #5225 or beyond reads zero.
        result.Values[0] = offset.X;
        result.Values[1] = offset.Y;
        result.Values[2] = offset.Z;
        result.Values[3] = offset.A;

        return result;
    }

    /// <summary>
    /// The offset the tool in the spindle has, one axis. Read by <c>#5401</c>–<c>#5409</c>.
    /// </summary>
    /// <remarks>
    /// The controller reports no tool offset of its own; <see cref="MachineModelUpdater"/> derives
    /// it from the work coordinate offset it reports (<c>agent/specs/grblhal-protocol.md</c> §5.5).
    /// </remarks>
    public double GetToolOffset(int axis) => AxisOf(_state.GetToolOffset(), axis);

    /// <summary>True when the controller reports a tool length offset that is not zero.</summary>
    private bool HasToolOffset()
    {
        Point6D offset = _state.GetToolOffset();

        return offset.X != 0d || offset.Y != 0d || offset.Z != 0d
            || offset.A != 0d || offset.B != 0d || offset.C != 0d
            || offset.U != 0d || offset.V != 0d || offset.W != 0d;
    }

    /// <summary>One axis of an XYZ value, or zero when the axis does not exist.</summary>
    private static double AxisOf(Point3D value, int axis) => axis switch
    {
        0 => value.X,
        1 => value.Y,
        2 => value.Z,
        _ => 0d
    };

    /// <summary>One axis of a 9-axis value, or <paramref name="fallback"/> when out of range.</summary>
    private static double AxisOf(Point6D value, int axis, double fallback = 0d) => axis switch
    {
        0 => value.X,
        1 => value.Y,
        2 => value.Z,
        3 => value.A,
        4 => value.B,
        5 => value.C,
        6 => value.U,
        7 => value.V,
        8 => value.W,
        _ => fallback
    };
}
