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
using ExpressionCoordinateSystem = GrblPilot.Core.Expressions.CoordinateSystem;

namespace GrblPilot.Core.Machine;

/// <summary>
/// Presents <see cref="IMachineState"/> as the <see cref="IMachine"/> view the NGC expression
/// evaluator reads. Parameters such as <c>#5220</c> (the active coordinate system) or
/// <c>#5420</c> (its offset) come from here.
/// </summary>
/// <remarks>
/// Members <see cref="IMachineState"/> does not carry yet return neutral values and are listed
/// below, so the gap is visible rather than implied:
/// <list type="bullet">
/// <item>positions (<see cref="GetPosition"/>, <see cref="GetG28Position"/>,
/// <see cref="GetG30Position"/>) — the state keeps its own position, and nothing feeds it;</item>
/// <item>the coordinate system table beyond the active one (<see cref="GetCoordSystem"/>);</item>
/// <item>feed rate, spindle speed, tool number, lathe mode and tool length offset mode, which the
/// parser tracks for itself while reading a program.</item>
/// </list>
/// </remarks>
public sealed class MachineStateView : IMachine
{
    private readonly IMachineState _state;

    public MachineStateView(IMachineState state)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
    }

    /// <inheritdoc/>
    public int Line => 0;

    /// <summary>Active work coordinate system as NGC numbers it (1 = G54 … 6 = G59).</summary>
    public int CoordSystem => Math.Clamp(_state.ActiveCoordinateSystem.Id - 53, 1, 6);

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
    public ToolLengthOffset ToolLengthOffset => ToolLengthOffset.Cancel;

    /// <inheritdoc/>
    public bool SpindleRpmMode => false;

    /// <inheritdoc/>
    public double SpindleRPM => 0d;

    /// <inheritdoc/>
    public double Feedrate => 0d;

    /// <inheritdoc/>
    public int Tool => 0;

    /// <inheritdoc/>
    public bool RetractOldZ => false;

    /// <inheritdoc/>
    public ToolInfo? SelectedTool => null;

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
    public double GetScaleFactor(int axis)
    {
        Point6D scale = _state.GetScaleFactors();

        return axis switch
        {
            0 => scale.X,
            1 => scale.Y,
            2 => scale.Z,
            3 => scale.A,
            4 => scale.B,
            5 => scale.C,
            _ => 1d
        };
    }

    /// <inheritdoc/>
    public double GetPosition(int axis) => 0d;

    /// <inheritdoc/>
    public double GetG28Position(int axis) => 0d;

    /// <inheritdoc/>
    public double GetG30Position(int axis) => 0d;

    /// <inheritdoc/>
    public double GetG92Offset(int axis)
    {
        Point6D offset = _state.GetG92Offset();

        return axis switch
        {
            0 => offset.X,
            1 => offset.Y,
            2 => offset.Z,
            3 => offset.A,
            4 => offset.B,
            5 => offset.C,
            _ => 0d
        };
    }

    /// <inheritdoc/>
    public ExpressionCoordinateSystem GetCoordSystem(int id)
    {
        var system = new ExpressionCoordinateSystem { Id = id, Code = $"G{id}" };
        CoordinateSystem active = _state.ActiveCoordinateSystem;

        if (active.Id != id)
        {
            // The other five systems are not held anywhere yet; a program that reads one gets an
            // offset of zero rather than a wrong number.
            return system;
        }

        system.Values[0] = active.OriginX;
        system.Values[1] = active.OriginY;
        system.Values[2] = active.OriginZ;
        system.Rotation = active.Rotation;

        return system;
    }

    /// <inheritdoc/>
    public double GetToolOffset(int axis)
    {
        Point6D offset = _state.GetToolOffset();

        return axis switch
        {
            0 => offset.X,
            1 => offset.Y,
            2 => offset.Z,
            3 => offset.A,
            4 => offset.B,
            5 => offset.C,
            _ => 0d
        };
    }
}
