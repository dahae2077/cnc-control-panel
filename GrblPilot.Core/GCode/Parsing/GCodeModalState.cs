/*
 * GCodeModalState.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Derived from CNC Core GCodeParser.cs ModalGroups enum and Machine class modal-state.
 */

/*
Copyright (c) 2019-2026, Io Engineering (Terje Io)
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

namespace GrblPilot.Core.GCode.Parsing;

/// <summary>
/// Bit flags for NIST RS274NGC modal groups.
///
/// A modal group contains G- or M-codes that are mutually exclusive;
/// issuing a second code from the same group in the same block is an error.
/// </summary>
[Flags]
public enum ModalGroups : long
{
    None = 0,

    // G-code modal groups
    G0  = 1L << 0,   // Non-modal: G4, G10, G28, G28.1, G30, G30.1, G53, G92, G92.1
    G1  = 1L << 1,   // Motion: G0, G1, G2, G3, G33, G38.2, G38.3, G38.4, G38.5, G76, G80
    G2  = 1L << 2,   // Plane selection: G17, G18, G19
    G3  = 1L << 3,   // Distance mode: G90, G91
    G4  = 1L << 4,   // Arc IJK distance mode: G90.1, G91.1
    G5  = 1L << 5,   // Feed rate mode: G93, G94
    G6  = 1L << 6,   // Units: G20, G21
    G7  = 1L << 7,   // Cutter radius compensation: G40 (G41/G42 not supported)
    G8  = 1L << 8,   // Tool length offset: G43, G43.1, G49
    G9  = 1L << 9,   // (unused in original)
    G10 = 1L << 10,  // Return mode in canned cycles: G98, G99
    G11 = 1L << 11,  // Scaling: G50, G51
    G12 = 1L << 12,  // Coordinate system: G54, G55, G56, G57, G58, G59
    G13 = 1L << 13,  // Path control mode: G61, G64
    G14 = 1L << 14,  // Spindle speed mode: G96, G97
    G15 = 1L << 15,  // Lathe diameter mode: G7, G8
    G16 = 1L << 16,  // Rotation: G68, G69

    // M-code modal groups (shifted up to avoid collision with future G groups)
    M4  = 1L << 20,  // Stopping: M0, M1, M2, M30
    M6  = 1L << 21,  // Tool change: M6
    M7  = 1L << 22,  // Spindle turning: M3, M4, M5
    M8  = 1L << 23,  // Coolant control: M7, M8, M9
    M9  = 1L << 24,  // Override control: M48, M49, M50, M51, M53, M56
    M10 = 1L << 25,  // User-defined M commands
}

/// <summary>
/// Holds the current modal state of the GCode interpreter.
/// This replaces the modal fields that were embedded in the original
/// Machine base class, making them testable and injectable.
/// </summary>
public class GCodeModalState
{
    // ── G-code modal state ──────────────────────────────────────

    /// <summary>Current motion mode (G0, G1, G2, G3, G5, G5.1, G33, G38.x, G76, G80-G89).</summary>
    public MotionMode MotionMode { get; set; } = MotionMode.G0;

    /// <summary>Active working plane (G17/G18/G19).</summary>
    public Plane Plane { get; set; } = Plane.XY;

    /// <summary>Absolute or incremental distance mode (G90/G91).</summary>
    public DistanceMode DistanceMode { get; set; } = DistanceMode.Absolute;

    /// <summary>Arc IJK mode (G90.1 absolute / G91.1 incremental).</summary>
    public IJKMode IJKMode { get; set; } = IJKMode.Incremental;

    /// <summary>Feed rate mode (G93 inverse time / G94 units per minute / G95 units per rev).</summary>
    public FeedRateMode FeedRateMode { get; set; } = FeedRateMode.UnitsPerMin;

    /// <summary>Length units (G20 imperial / G21 metric).</summary>
    public Units Units { get; set; } = Units.Metric;

    /// <summary>Cutter radius compensation (G40 off).</summary>
    public bool CutterCompensation { get; set; } = false;

    /// <summary>Tool length offset state.</summary>
    public ToolLengthOffset ToolLengthOffset { get; set; } = ToolLengthOffset.Cancel;

    /// <summary>Return mode in canned cycles (G98 old Z / G99 R-plane).</summary>
    public bool RetractOldZ { get; set; } = true;

    /// <summary>Scaling active (G51).</summary>
    public bool IsScaled { get; set; } = false;

    /// <summary>Current coordinate system index (0=G54 .. 8=G59.3).</summary>
    public int CoordSystem { get; set; } = 0;

    /// <summary>Path control mode (G61 exact stop / G64 continuous).</summary>
    public Commands PathControlMode { get; set; } = Commands.G64;

    /// <summary>Spindle RPM mode: true = RPM (G97), false = CSS (G96).</summary>
    public bool SpindleRpmMode { get; set; } = true;

    /// <summary>Lathe mode (G7 diameter / G8 radius / disabled).</summary>
    public LatheMode LatheMode { get; set; } = LatheMode.Disabled;

    /// <summary>Rotation active (G68).</summary>
    public bool RotationActive { get; set; } = false;

    // ── M-code modal state ──────────────────────────────────────

    /// <summary>Spindle state (M3 CW / M4 CCW / M5 off).</summary>
    public SpindleState SpindleState { get; set; } = SpindleState.Off;

    /// <summary>Coolant state (M7 mist / M8 flood / M9 off).</summary>
    public CoolantState CoolantState { get; set; } = CoolantState.Off;

    /// <summary>Override control.</summary>
    public Commands OverrideControl { get; set; } = Commands.Undefined;

    /// <summary>Program flow command (M0/M1/M2/M30).</summary>
    public Commands ProgramFlow { get; set; } = Commands.Undefined;

    // ── Mutable state ───────────────────────────────────────────

    public bool IsImperial => Units == Units.Imperial;

    /// <summary>Current feed rate (in metric units).</summary>
    public double FeedRate { get; set; } = 0d;

    /// <summary>Current tool number.</summary>
    public int Tool { get; set; } = 0;

    /// <summary>Current line number.</summary>
    public int Line { get; set; } = 0;

    /// <summary>Scale factors per axis.</summary>
    private double[] ScaleFactors { get; } = new double[9] { 1, 1, 1, 1, 1, 1, 1, 1, 1 };

    // ── Methods ─────────────────────────────────────────────────

    /// <summary>
    /// Reset all modal state to power-on defaults.
    /// </summary>
    public void Reset()
    {
        MotionMode = MotionMode.G0;
        Plane = Plane.XY;
        DistanceMode = DistanceMode.Absolute;
        IJKMode = IJKMode.Incremental;
        FeedRateMode = FeedRateMode.UnitsPerMin;
        Units = Units.Metric;
        CutterCompensation = false;
        ToolLengthOffset = ToolLengthOffset.Cancel;
        RetractOldZ = true;
        IsScaled = false;
        CoordSystem = 0;
        PathControlMode = Commands.G64;
        SpindleRpmMode = true;
        LatheMode = LatheMode.Disabled;
        RotationActive = false;

        SpindleState = SpindleState.Off;
        CoolantState = CoolantState.Off;
        OverrideControl = Commands.Undefined;
        ProgramFlow = Commands.Undefined;

        FeedRate = 0d;
        Tool = 0;
        Line = 0;

        for (int i = 0; i < ScaleFactors.Length; i++)
            ScaleFactors[i] = 1d;
    }

    /// <summary>
    /// Check whether <paramref name="group"/> conflicts with any group
    /// already set in <paramref name="groupsSeen"/>.
    /// Returns true when a conflict exists.
    /// </summary>
    public static bool CheckConflict(ModalGroups groupsSeen, ModalGroups group)
    {
        return groupsSeen.HasFlag(group);
    }

    /// <summary>
    /// Add <paramref name="group"/> to <paramref name="groupsSeen"/> and
    /// return the updated set.
    /// </summary>
    public static ModalGroups AddGroup(ModalGroups groupsSeen, ModalGroups group)
    {
        return groupsSeen | group;
    }

    /// <summary>
    /// Update modal state from a parsed command token.
    /// Called by GCodeParser after tokens are built.
    /// </summary>
    public void Update(Commands cmd)
    {
        switch (cmd)
        {
            // ── Motion mode ──────────────────────────────
            case Commands.G0:  MotionMode = MotionMode.G0;  break;
            case Commands.G1:  MotionMode = MotionMode.G1;  break;
            case Commands.G2:  MotionMode = MotionMode.G2;  break;
            case Commands.G3:  MotionMode = MotionMode.G3;  break;
            case Commands.G5:  MotionMode = MotionMode.G5;  break;
            case Commands.G5_1: MotionMode = MotionMode.G5_1; break;
            case Commands.G33: MotionMode = MotionMode.G33; break;
            case Commands.G33_1: MotionMode = MotionMode.G33_1; break;
            case Commands.G38_2: MotionMode = MotionMode.G38_2; break;
            case Commands.G38_3: MotionMode = MotionMode.G38_3; break;
            case Commands.G38_4: MotionMode = MotionMode.G38_4; break;
            case Commands.G38_5: MotionMode = MotionMode.G38_5; break;
            case Commands.G76: MotionMode = MotionMode.G76; break;
            case Commands.G80: MotionMode = MotionMode.G80; break;
            case Commands.G73: MotionMode = MotionMode.G73; break;
            case Commands.G81: MotionMode = MotionMode.G81; break;
            case Commands.G82: MotionMode = MotionMode.G82; break;
            case Commands.G83: MotionMode = MotionMode.G83; break;
            case Commands.G84: MotionMode = MotionMode.G84; break;
            case Commands.G85: MotionMode = MotionMode.G85; break;
            case Commands.G86: MotionMode = MotionMode.G86; break;
            case Commands.G89: MotionMode = MotionMode.G89; break;

            // ── Plane ─────────────────────────────────────
            case Commands.G17: Plane = Plane.XY; break;
            case Commands.G18: Plane = Plane.XZ; break;
            case Commands.G19: Plane = Plane.YZ; break;

            // ── Distance mode ─────────────────────────────
            case Commands.G90: DistanceMode = DistanceMode.Absolute; break;
            case Commands.G91: DistanceMode = DistanceMode.Incremental; break;

            // ── IJK mode ──────────────────────────────────
            case Commands.G90_1: IJKMode = IJKMode.Absolute; break;
            case Commands.G91_1: IJKMode = IJKMode.Incremental; break;

            // ── Feed rate mode ────────────────────────────
            case Commands.G93: FeedRateMode = FeedRateMode.InverseTime; break;
            case Commands.G94: FeedRateMode = FeedRateMode.UnitsPerMin; break;
            case Commands.G95: FeedRateMode = FeedRateMode.UnitsPerRev; break;

            // ── Units ─────────────────────────────────────
            case Commands.G20: Units = Units.Imperial; break;
            case Commands.G21: Units = Units.Metric; break;

            // ── Cutter radius compensation ────────────────
            case Commands.G40: CutterCompensation = false; break;

            // ── Tool length offset ────────────────────────
            case Commands.G43:   ToolLengthOffset = ToolLengthOffset.Enable; break;
            case Commands.G43_1: ToolLengthOffset = ToolLengthOffset.EnableDynamic; break;
            case Commands.G43_2: ToolLengthOffset = ToolLengthOffset.ApplyAdditional; break;
            case Commands.G49:   ToolLengthOffset = ToolLengthOffset.Cancel; break;

            // ── Return mode ───────────────────────────────
            case Commands.G98: RetractOldZ = true; break;
            case Commands.G99: RetractOldZ = false; break;

            // ── Path control ──────────────────────────────
            case Commands.G61:   PathControlMode = Commands.G61; break;
            case Commands.G61_1: PathControlMode = Commands.G61_1; break;
            case Commands.G64:   PathControlMode = Commands.G64; break;

            // ── Spindle RPM mode ──────────────────────────
            case Commands.G96: SpindleRpmMode = false; break;
            case Commands.G97: SpindleRpmMode = true; break;

            // ── Lathe mode ────────────────────────────────
            case Commands.G7: LatheMode = LatheMode.Diameter; break;
            case Commands.G8: LatheMode = LatheMode.Radius; break;

            // ── Rotation ──────────────────────────────────
            case Commands.G68: RotationActive = true; break;
            case Commands.G69: RotationActive = false; break;

            // ── Spindle ───────────────────────────────────
            case Commands.M3: SpindleState = SpindleState.CW; break;
            case Commands.M4: SpindleState = SpindleState.CCW; break;
            case Commands.M5: SpindleState = SpindleState.Off; break;

            // ── Coolant ───────────────────────────────────
            case Commands.M7: CoolantState = CoolantState.Mist; break;
            case Commands.M8: CoolantState = CoolantState.Flood; break;
            case Commands.M9: CoolantState = CoolantState.Off; break;

            // ── Override ──────────────────────────────────
            case Commands.M48:
            case Commands.M49:
            case Commands.M50:
            case Commands.M51:
            case Commands.M52:
            case Commands.M53:
            case Commands.M56: OverrideControl = cmd; break;

            // ── Program flow ──────────────────────────────
            case Commands.M0:
            case Commands.M1:
            case Commands.M2:
            case Commands.M30: ProgramFlow = cmd; break;
        }
    }
}
