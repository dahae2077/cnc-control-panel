/*
 * MachineState.cs - part of ioSender Core library
 *
 * Lightweight machine state implementation.
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2021, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without modification,
are permitted provided that the following conditions are met:

· Redistributions of source code must retain the above copyright notice, this
list of conditions and the following disclaimer.

· Redistributions in binary form must reproduce the above copyright notice, this
list of conditions and the following disclaimer in the documentation and/or
other materials provided with the distribution.

· Neither the name of the copyright holder nor the names of its contributors may
be used to endorse or promote products derived from this software without
specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE LIABLE FOR
ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES
(INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES;
LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER CAUSED AND ON
ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT
(INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS
SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using GrblPilot.Core.GCode;

using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.Machine;

/// <summary>
/// Default implementation of IMachineState.
/// Tracks CNC machine modal state, coordinate systems, offsets, and scaling.
/// </summary>
public class MachineState : IMachineState
{
    private CoordinateSystem? _activeCoordSystem;
    private Point6D _machinePos;
    private Point6D _maxTravel;
    private double _spindleMinRPM;
    private double _spindleMaxRPM;
    private double _maxFeedRate;
    private double _feedRate;
    private double _spindleRPM;
    private double _feedOverride = 100d;
    private double _spindleOverride = 100d;
    private bool _feedHold;
    private Protocol.HomedState _homedState = Protocol.HomedState.Unknown;
    private int _homedAxes;
    private Point6D _probePosition;
    private bool _probeSucceeded;
    private int _currentTool;
    private string _toolCode = string.Empty;
    private Point6D _g92Offset;
    private Point6D _toolOffset;
    private Point6D _scaleFactors = new() { X = 1, Y = 1, Z = 1, A = 1, B = 1, C = 1, U = 1, V = 1, W = 1 };
    private double _rotation;
    private int _coordSystemIndex = 1; // default G54

    public MachineState()
    {
        ActiveCoordinateSystem = new CoordinateSystem { Id = 54, Code = "G54" };
    }

    public Point6D MachinePosition
    {
        get => _machinePos;
        set => _machinePos = value;
    }

    /// <inheritdoc/>
    public Point6D MaxTravel => _maxTravel;

    /// <inheritdoc/>
    public double SpindleMinRPM => _spindleMinRPM;

    /// <inheritdoc/>
    public double SpindleMaxRPM => _spindleMaxRPM;

    /// <inheritdoc/>
    public double MaxFeedRate => _maxFeedRate;

    /// <inheritdoc/>
    public double FeedRate => _feedRate;

    /// <inheritdoc/>
    public double SpindleRPM => _spindleRPM;

    /// <inheritdoc/>
    public double FeedOverride => _feedOverride;

    /// <inheritdoc/>
    public double SpindleOverride => _spindleOverride;

    /// <inheritdoc/>
    public bool FeedHold => _feedHold;

    /// <inheritdoc/>
    public Protocol.HomedState HomedState => _homedState;

    /// <inheritdoc/>
    public int HomedAxes => _homedAxes;

    /// <inheritdoc/>
    public Point6D ProbePosition => _probePosition;

    /// <inheritdoc/>
    public bool ProbeSucceeded => _probeSucceeded;

    /// <inheritdoc/>
    public int CurrentTool => _currentTool;

    /// <inheritdoc/>
    public string ToolCode => _toolCode;

    public Point6D WorkPosition
    {
        get
        {
            var wp = _machinePos;
            var cs = ActiveCoordinateSystem;
            wp.X -= cs.OriginX;
            wp.Y -= cs.OriginY;
            wp.Z -= cs.OriginZ;
            wp.X -= _g92Offset.X;
            wp.Y -= _g92Offset.Y;
            wp.Z -= _g92Offset.Z;
            wp.X -= _toolOffset.X;
            wp.Y -= _toolOffset.Y;
            wp.Z -= _toolOffset.Z;
            return wp;
        }
    }

    public CoordinateSystem ActiveCoordinateSystem
    {
        get => _activeCoordSystem!;
        set => _activeCoordSystem = value;
    }

    public MotionMode MotionMode { get; set; } = MotionMode.G0;
    public DistanceMode DistanceMode { get; set; } = DistanceMode.Absolute;
    public FeedRateMode FeedRateMode { get; set; } = FeedRateMode.UnitsPerMin;
    public Plane Plane { get; set; } = Plane.XY;
    public IJKMode IJKMode { get; set; } = IJKMode.Absolute;
    public Units Units { get; set; } = Units.Metric;
    public SpindleState SpindleState { get; set; } = SpindleState.Off;
    public CoolantState CoolantState { get; set; } = CoolantState.Off;

    public Point6D GetG92Offset() => _g92Offset;
    public Point6D GetToolOffset() => _toolOffset;
    public Point6D GetScaleFactors() => _scaleFactors;
    public double GetRotation() => _rotation;

    public void SetCoordinateSystem(int index)
    {
        _coordSystemIndex = index;
    }

    /// <inheritdoc/>
    public void SetMachinePosition(Point6D position)
    {
        MachinePosition = position;
    }

    /// <inheritdoc/>
    public void SetMaxTravel(Point6D travel)
    {
        _maxTravel = travel;
    }

    /// <inheritdoc/>
    public void SetSpindleRange(double minRPM, double maxRPM)
    {
        _spindleMinRPM = minRPM;
        _spindleMaxRPM = maxRPM;
    }

    /// <inheritdoc/>
    public void SetMaxFeedRate(double maxFeedRate)
    {
        _maxFeedRate = maxFeedRate;
    }

    /// <inheritdoc/>
    public void SetFeedRate(double feedRate)
    {
        _feedRate = feedRate;
    }

    /// <inheritdoc/>
    public void SetSpindleRPM(double rpm)
    {
        _spindleRPM = rpm;
    }

    /// <inheritdoc/>
    public void SetOverrides(double feedPercent, double spindlePercent)
    {
        _feedOverride = feedPercent;
        _spindleOverride = spindlePercent;
    }

    /// <inheritdoc/>
    public void SetFeedHold(bool hold)
    {
        _feedHold = hold;
    }

    /// <inheritdoc/>
    public void SetHomed(Protocol.HomedState state, int axes)
    {
        _homedState = state;
        _homedAxes = axes;
    }

    /// <inheritdoc/>
    public void SetProbeResult(Point6D position, bool success)
    {
        _probePosition = position;
        _probeSucceeded = success;
    }

    /// <inheritdoc/>
    public void SetCurrentTool(int tool)
    {
        _currentTool = tool;
    }

    /// <inheritdoc/>
    public void SetToolCode(string code)
    {
        _toolCode = code ?? string.Empty;
    }

    /// <inheritdoc/>
    public void SetActiveCoordinateSystem(CoordinateSystem system)
    {
        ActiveCoordinateSystem = system;
    }

    /// <inheritdoc/>
    public void SetSpindleState(SpindleState state)
    {
        SpindleState = state;
    }

    /// <inheritdoc/>
    public void SetCoolantState(CoolantState state)
    {
        CoolantState = state;
    }

    public void SetG92Offset(Point6D offset)
    {
        _g92Offset = offset;
    }

    public void SetToolOffset(Point6D offset)
    {
        _toolOffset = offset;
    }

    public void SetScaleFactors(Point6D scale)
    {
        _scaleFactors = scale;
    }

    public void Reset()
    {
        _machinePos = default;
        _g92Offset = default;
        _toolOffset = default;
        _scaleFactors = new Point6D { X = 1, Y = 1, Z = 1, A = 1, B = 1, C = 1, U = 1, V = 1, W = 1 };
        _rotation = 0;
        _feedRate = 0;
        _spindleRPM = 0;
        _feedOverride = 100d;
        _spindleOverride = 100d;
        _feedHold = false;
        _homedState = Protocol.HomedState.Unknown;
        _homedAxes = 0;
        _probePosition = default;
        _probeSucceeded = false;
        _currentTool = 0;
        _toolCode = string.Empty;
        MotionMode = MotionMode.G0;
        DistanceMode = DistanceMode.Absolute;
        FeedRateMode = FeedRateMode.UnitsPerMin;
        Plane = Plane.XY;
        IJKMode = IJKMode.Absolute;
        Units = Units.Metric;
        SpindleState = SpindleState.Off;
        CoolantState = CoolantState.Off;
    }
}

/// <summary>
/// A coordinate system with origin offset (G54-G59, G28, G30, G92).
/// </summary>
public class CoordinateSystem
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public double Rotation { get; set; }
    internal double OriginX { get; set; }
    internal double OriginY { get; set; }
    internal double OriginZ { get; set; }
}
