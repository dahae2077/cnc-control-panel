/*
 * GCodeEmulator.cs - part of ioSender Core library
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

/// <summary>
/// Walks parsed GCode tokens and resolves them into a flat stream
/// of absolute-coordinate <see cref="RunAction"/> moves.
///
/// Implementation is split across partial files:
/// - GCodeEmulator.cs          (this file)   — state, main loop, modal commands
/// - GCodeEmulator.Motion.cs   — G0/G1/G2/G3/G5/G33/G38/G76 handling
/// - GCodeEmulator.Canned.cs   — G73-G89 canned cycle decomposition
/// </summary>
public partial class GCodeEmulator : IGCodeEmulator
{
    /// <summary>Millimetres per inch, the factor G20 selects.</summary>
    private const double InchToMillimetre = 25.4d;

    // ── machine state ──
    private double[] _machinePos = new double[9];
    private double[] _programPos = new double[9];    // position in the active coordinate system
    private double[] _startPosition = new double[9]; // where a run begins (homed position)
    private bool _isRelative;            // G90=false, G91=true
    private Plane _plane = Plane.XY;     // G17
    private double _unitFactor = 1d;     // G20 = 25.4 (inch program), G21 = 1
    private double _feedrate;
    private double _spindleRpm;
    private SpindleState _spindleState;
    private CoolantState _coolantState;

    // ── offsets ──
    private double[] _startG92Offset = new double[9]; // G92 the machine already applies
    private double[] _offsets = new double[9];       // active G54-G59 offset
    private double[] _g92Offsets = new double[9];    // G92 offsets
    private double[] _toolOffsets = new double[9];   // G43 length offsets
    private double[] _scaleFactors = { 1, 1, 1, 1, 1, 1, 1, 1, 1 };
    private double _rotation;                        // degrees, XY plane

    /// <summary>Work offsets read from the machine, indexed 1..9 for G54..G59.3.</summary>
    private readonly Point3D[] _workOffsets = new Point3D[CoordinateSystemCount + 1];

    private int _activeCoordinateSystem = 1;         // G54

    // ── canned cycle state ──
    private bool _retractOldZ = true;   // G98=false, G99=true

    // ── reused action ──
    private RunAction _action;

    // ── flow-control ──
    private readonly Stack<FlowStackEntry> _flowStack = new();
    private readonly List<Subroutine> _subroutines = new();

    /// <summary>Current active work plane (G17/G18/G19).</summary>
    public Plane Plane => _plane;

    /// <summary>True when in incremental distance mode (G91).</summary>
    public bool IsRelative => _isRelative;

    /// <summary>
    /// Program-unit to millimetre factor (25.4 after G20, else 1). GCode positions stay in the
    /// units the program was written in; consumers that display millimetres apply this.
    /// </summary>
    public double UnitFactor => _unitFactor;

    /// <summary>
    /// Last programmed feed rate (F word). Part of the modal machine state the emulator
    /// tracks so a viewer can annotate moves; nothing consumes it yet.
    /// </summary>
    public double Feedrate => _feedrate;

    /// <summary>Last programmed spindle speed (S word).</summary>
    public double SpindleRpm => _spindleRpm;

    /// <summary>Spindle direction from the last M3/M4/M5 (modal state).</summary>
    public SpindleState SpindleState => _spindleState;

    /// <summary>Active coolant outputs from the last M7/M8/M9 (modal state).</summary>
    public CoolantState CoolantState => _coolantState;

    /// <inheritdoc/>
    /// <remarks>
    /// The position is remembered and re-applied by every run, so it survives
    /// <see cref="Execute"/>'s state reset. The viewer uses the origin; a homed machine would
    /// pass its machine position here to see the program where it will actually be cut.
    /// </remarks>
    public void SetStartPosition(Point3D position)
    {
        _startPosition[0] = position.X;
        _startPosition[1] = position.Y;
        _startPosition[2] = position.Z;

        _machinePos[0] = position.X;
        _machinePos[1] = position.Y;
        _machinePos[2] = position.Z;

        UpdateProgramPosition();
    }

    /// <inheritdoc/>
    public void SetWorkOffset(int coordinateSystem, Point3D offset)
    {
        // 1..9 is G54..G59.3; anything else is not a work coordinate system.
        if (coordinateSystem < 1 || coordinateSystem > CoordinateSystemCount)
            return;

        _workOffsets[coordinateSystem] = offset;

        if (coordinateSystem == _activeCoordinateSystem)
        {
            LoadActiveWorkOffset();
            UpdateMachinePosition();
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Remembered and re-applied by every run, so it survives <see cref="Execute"/>'s state
    /// reset. The tool does not move: the program position is re-expressed in the shifted frame,
    /// which is what the operator would see on the DRO.
    /// </remarks>
    public void SetG92Offset(Point3D offset)
    {
        _startG92Offset[0] = offset.X;
        _startG92Offset[1] = offset.Y;
        _startG92Offset[2] = offset.Z;

        for (int i = 0; i < 9; i++)
            _g92Offsets[i] = _startG92Offset[i];

        UpdateProgramPosition();
    }

    /// <inheritdoc/>
    public IEnumerable<RunAction> Execute(IReadOnlyList<GCodeToken> tokens,
                                          double arcResolution = GCodeViewerConfig.DefaultArcResolution)
    {
        ResetState();
        return Run(tokens, arcResolution);
    }

    /// <summary>Reset all mutable state before a fresh emulation run.</summary>
    private void ResetState()
    {
        for (int i = 0; i < 9; i++)
        {
            _machinePos[i] = _startPosition[i];
            _offsets[i] = 0;
            _g92Offsets[i] = _startG92Offset[i];   // an active G92 outlives the reset
            _toolOffsets[i] = 0;
            _scaleFactors[i] = 1;
        }
        _activeCoordinateSystem = 1;   // G54 is the default coordinate system
        LoadActiveWorkOffset();
        UpdateProgramPosition();
        _isRelative = false;
        _plane = Plane.XY;
        _latheMode = LatheMode.Disabled;
        _unitFactor = 1d;
        _feedrate = 0;
        _spindleRpm = 0;
        _spindleState = SpindleState.Off;
        _coolantState = CoolantState.Off;
        ClearRotation();
        _retractOldZ = true;
        _flowStack.Clear();
        _subroutines.Clear();
        _action = default;
    }

    /// <summary>Main token-processing loop.</summary>
    private IEnumerable<RunAction> Run(IReadOnlyList<GCodeToken> tokens, double arcResolution)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            GCodeToken token = tokens[i];
            Point3D current = MachinePosition();

            _action = new RunAction
            {
                // End starts where the block begins: a block that turns out not to move the tool
                // must not look like a move to (0, 0, 0), which is what the default value meant.
                Start = current,
                End = current,
                Token = token,
                Rotation = _rotation,
                UnitFactor = _unitFactor,
                Feed = _feedrate,
                LineNumber = token.LineNumber
            };

            switch (token.Command)
            {
                // ── modal state commands ──
                case Commands.G90: _isRelative = false; break;
                case Commands.G91: _isRelative = true; break;
                case Commands.G17: _plane = Plane.XY; break;
                case Commands.G18: _plane = Plane.XZ; break;
                case Commands.G19: _plane = Plane.YZ; break;
                case Commands.G20: _unitFactor = InchToMillimetre; break;
                case Commands.G21: _unitFactor = 1d; break;

                // ── lathe mode ──
                // Which frame X is in — a diameter (G7) or the radius (G8). The emulator itself keeps
                // the program's own numbers; what a consumer does with them is LatheMode's business.
                case Commands.G7: _latheMode = LatheMode.Diameter; break;
                case Commands.G8: _latheMode = LatheMode.Radius; break;

                // ── coordinate system selection ──
                // The stored offsets come from the machine (see SetWorkOffset); selecting one
                // re-expresses the current position in it without moving the tool.
                case Commands.G54: SelectCoordinateSystem(1); break;
                case Commands.G55: SelectCoordinateSystem(2); break;
                case Commands.G56: SelectCoordinateSystem(3); break;
                case Commands.G57: SelectCoordinateSystem(4); break;
                case Commands.G58: SelectCoordinateSystem(5); break;
                case Commands.G59: SelectCoordinateSystem(6); break;

                // The systems past G59 are written with a decimal point. A block that selected one
                // was dropped, so the program kept being drawn in whichever system was active.
                case Commands.G59_1: SelectCoordinateSystem(7); break;
                case Commands.G59_2: SelectCoordinateSystem(8); break;
                case Commands.G59_3: SelectCoordinateSystem(9); break;

                // ── distance mode ──
                case Commands.G90_1:
                    // absolute arc distance mode (default)
                    break;
                case Commands.G91_1:
                    // incremental arc distance mode — handled by token
                    break;

                // ── return mode for canned cycles ──
                case Commands.G98: _retractOldZ = true; break;
                case Commands.G99: _retractOldZ = false; break;

                // ── G92 offsets ──
                case Commands.G92:
                    if (token is GCAxisCommand9 g92)
                        ApplyG92(g92);
                    break;
                case Commands.G92_1:
                    for (int a = 0; a < 9; a++) _g92Offsets[a] = 0;

                    // Cancelling the offset does not move the tool: the program position is
                    // re-expressed in the unshifted frame, as selecting a coordinate system does.
                    // Left as it was, the axes the program does not mention stayed at the old
                    // program values and jumped on the next move.
                    UpdateProgramPosition();
                    break;

                // ── tool length offset ──
                // G43 names the tool with its H word and the table holds the length; G43.1/G43.2
                // carry the offset in the block's own axis words. Either way the tool does not
                // move: what changes is where the program reads it from (the ToolLength part).
                case Commands.G43:
                    if (token is GCToolOffsets g43)
                        ApplyToolLength(g43.H);
                    break;
                case Commands.G43_1:
                case Commands.G43_2:
                    if (token is GCToolOffsets dynamicOffset)
                        ApplyDynamicToolLength(dynamicOffset);
                    break;
                case Commands.G49:
                    ClearToolLength();
                    break;

                // ── straight motion (handled in the Motion partial) ──
                case Commands.G0:
                case Commands.G1:
                case Commands.G33:
                case Commands.G38_2 or Commands.G38_3 or Commands.G38_4
                     or Commands.G38_5:
                    ProcessMotion(token);
                    break;

                // ── curved motion (handled in the Curves partial) ──
                // Subdivided here rather than by the renderer: the coordinate-system transform
                // (work offsets, G68 rotation, G51 scaling) is modal state only this class has,
                // and a curve tessellated outside it would disagree with the straight moves
                // before and after it.
                case Commands.G2:
                case Commands.G3:
                case Commands.G5:
                case Commands.G5_1:
                    foreach (RunAction curve in ProcessCurve(token, arcResolution))
                        yield return curve;

                    continue;

                // ── canned cycles ──
                case Commands.G73 or Commands.G81 or Commands.G82 or Commands.G83
                     or Commands.G85 or Commands.G86 or Commands.G89:
                    foreach (var a in ProcessCannedCycle(token))
                        yield return a;
                    _action.Token = new GCodeToken(Commands.Undefined, 0, false);
                    continue;

                // ── canned cycle cancel ──
                // No persistent canned-cycle state to clear yet (the R plane is carried on
                // the emitted moves); G80 is filtered out of the yield below.
                case Commands.G80:
                    break;

                // ── threading (simplified — pass through) ──
                case Commands.G76:
                    ProcessMotion(token);
                    break;

                // ── feed / spindle / tool ──
                case Commands.Feedrate:
                    if (token is GCFeedrate fr) _feedrate = fr.Feedrate;
                    break;
                case Commands.SpindleRPM:
                    if (token is GCSpindleRPM sr) _spindleRpm = sr.SpindleRPM;
                    break;
                case Commands.M3: _spindleState = SpindleState.CW; break;
                case Commands.M4: _spindleState = SpindleState.CCW; break;
                case Commands.M5: _spindleState = SpindleState.Off; break;
                case Commands.M7:
                    _coolantState |= CoolantState.Mist;
                    break;
                case Commands.M8:
                    _coolantState |= CoolantState.Flood;
                    break;
                case Commands.M9:
                    _coolantState = CoolantState.Off;
                    break;

                // ── scaling ──
                case Commands.G51:
                    if (token is GCScaling scl)
                        ApplyScaling(scl);
                    break;
                case Commands.G50:
                    for (int a = 0; a < 9; a++) _scaleFactors[a] = 1;
                    ClearRotation();
                    break;

                // ── rotation ──
                case Commands.G68:
                    if (token is GCRotate rot)
                        ApplyRotation(rot);
                    break;
                case Commands.G69:
                    ClearRotation();
                    break;

                // ── flow control (simplified — skip) ──
                default:
                    break;
            }

            // Report the move only when the block really produced one.
            if (IsReportableMove(_action))
                yield return _action;

            // Next move starts where this one ended
            _action.Start = MachinePosition();
        }
    }

    /// <summary>
    /// True when a processed block produced a move a consumer should see: its command moves the
    /// tool and it changed the position.
    /// </summary>
    /// <remarks>
    /// The test is a whitelist of moving commands rather than a list of the state-only ones to
    /// skip. The block that only rewrites state is exactly the block that does not move, and any
    /// future modal command would otherwise have to be added to an exclusion list to stay
    /// invisible. Written as one boolean expression the displacement test must also cover all
    /// the commands: `a &amp;&amp; b || c` binds as `(a &amp;&amp; b) || c`, which is how a move
    /// away from the origin used to slip through with only a Y or Z component.
    /// </remarks>
    private static bool IsReportableMove(in RunAction action)
    {
        if (!IsMotionCommand(action.Token.Command))
            return false;

        return action.Start.X != action.End.X
            || action.Start.Y != action.End.Y
            || action.Start.Z != action.End.Z;
    }

    /// <summary>Commands that move the tool along a path.</summary>
    private static bool IsMotionCommand(Commands command) => command is
        Commands.G0 or Commands.G1
        or Commands.G2 or Commands.G3          // subdivided by ProcessCurve, so they never get here
        or Commands.G5 or Commands.G5_1
        or Commands.G33
        or Commands.G38_2 or Commands.G38_3 or Commands.G38_4 or Commands.G38_5
        or Commands.G76;

    /// <summary>
    /// G92: make the tool's current position read as the programmed values without moving it.
    /// The program position takes the new values; the offset absorbs the difference so the
    /// machine stays where it is.
    /// </summary>
    private void ApplyG92(GCAxisCommand9 cmd)
    {
        AxisFlags flags = cmd.AxisFlags;

        for (int i = 0; i < 9; i++)
        {
            if (flags.HasFlag(GCodeTokenHelper.AxisFlag[i]))
                _programPos[i] = cmd.Values[i];
        }

        // Where the new program position would put the tool without a G92 offset.
        double[] withoutG92 = new double[9];
        for (int i = 0; i < 9; i++)
            withoutG92[i] = _programPos[i] * _scaleFactors[i];

        if (_rotation != 0d)
            RotateProgramFrame(withoutG92, inverse: false);

        for (int i = 0; i < 9; i++)
        {
            if (!flags.HasFlag(GCodeTokenHelper.AxisFlag[i]))
                continue;

            _g92Offsets[i] = _machinePos[i] - withoutG92[i] - _offsets[i] - _toolOffsets[i];
        }
    }

    // ── helper: apply scaling ──
    private void ApplyScaling(GCScaling cmd)
    {
        var vals = cmd.Values;
        var flags = cmd.AxisFlags;
        for (int i = 0; i < 9; i++)
        {
            if (flags.HasFlag(GCodeTokenHelper.AxisFlag[i]))
                _scaleFactors[i] = vals[i];
        }
    }

    #region internal types

    // O-word flow control (IF/ELSEIF/ELSE/ENDIF/WHILE, subroutines) is not implemented yet:
    // the stack and subroutine list are only cleared between runs, so these holders are
    // declared as properties — they are scaffolding with a documented default, not fields
    // that some code forgot to assign (CS0649).
    internal struct FlowStackEntry
    {
        public uint Label { get; set; }

        /// <summary>IF, ELSEIF, ELSE or ENDIF.</summary>
        public string? Op { get; set; }

        public string? Expr { get; set; }

        public int Repeats { get; set; }

        public bool Skip { get; set; }

        public bool Handled { get; set; }
    }

    internal class Subroutine
    {
        public uint Label { get; set; }

        public List<GCodeToken> Tokens { get; } = new();
    }

    #endregion
}
