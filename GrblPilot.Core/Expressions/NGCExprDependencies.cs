/*
 * NGCExprDependencies.cs - part of ioSender Core library
 *
 * Interface and minimal types required by the RS274/NGC expression evaluator.
 * The concrete Machine implementation will be ported separately.
 *
 * v0.01 / 2026-06-19 / Io Engineering (Terje Io)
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

namespace GrblPilot.Core.Expressions
{
    /// <summary>
    /// Minimal coordinate-system snapshot. The full Position/CoordinateSystem
    /// hierarchy will be ported separately.
    /// </summary>
    public class CoordinateSystem
    {
        public double[] Values { get; set; } = new double[9];
        public string Code { get; set; } = string.Empty;
        public int Id { get; set; }
        public double Rotation { get; set; }
    }

    /// <summary>
    /// Minimal tool-info snapshot used by the expression evaluator.
    /// </summary>
    public class ToolInfo
    {
        public string Code { get; set; } = string.Empty;
    }

    /// <summary>
    /// Stub for global Grbl capability/state information.
    /// The full GrblInfo static class will be ported separately.
    /// </summary>
    public static class GrblInfo
    {
        public static int NumAxes = 3;
    }

    /// <summary>
    /// Stub for Grbl work-parameter persistence.
    /// The full GrblWorkParameters static class will be ported separately.
    /// </summary>
    public static class GrblWorkParameters
    {
        public static CoordinateSystem ProbePosition { get; set; } = new CoordinateSystem();
        public static bool ProbeSuccesful { get; set; }

        public static void Get()
        {
            // Stub – the real implementation queries the controller.
        }
    }

    /// <summary>
    /// Interface for the machine-state provider consumed by the NGC expression
    /// evaluator.  The concrete Machine class (formerly in CNC.Core) will
    /// implement this interface once ported.
    /// </summary>
    public interface IMachine
    {
        int Line { get; }
        int CoordSystem { get; }
        MotionMode MotionMode { get; }
        FeedRateMode FeedRateMode { get; }
        DistanceMode DistanceMode { get; }
        Plane Plane { get; }
        IJKMode IJKMode { get; }
        LatheMode LatheMode { get; }
        CoolantState CoolantState { get; }
        SpindleState SpindleState { get; }
        ToolLengthOffset ToolLengthOffset { get; }
        bool SpindleRpmMode { get; }
        double SpindleRPM { get; }
        double Feedrate { get; }

        /// <summary>
        /// Feed override the controller reports, in percent (<c>100</c> = no override). Read by
        /// <c>#&lt;_feed_override&gt;</c>.
        /// </summary>
        double FeedOverride { get; }

        /// <summary>
        /// Spindle override the controller reports, in percent (<c>100</c> = no override). Read by
        /// <c>#&lt;_speed_override&gt;</c>.
        /// </summary>
        double SpindleOverride { get; }

        /// <summary>
        /// Whether the controller is holding feed. Read by <c>#&lt;_feed_hold&gt;</c>.
        /// </summary>
        bool FeedHold { get; }

        /// <summary>
        /// Whether the machine knows where it is. Read by <c>#&lt;_homed_state&gt;</c>.
        /// </summary>
        Protocol.HomedState HomedState { get; }

        /// <summary>
        /// Which axes are homed, as a bitmask (X = 1, Y = 2, Z = 4, …). Read by
        /// <c>#&lt;_homed_axes&gt;</c>.
        /// </summary>
        int HomedAxes { get; }

        int Tool { get; }
        bool RetractOldZ { get; }
        ToolInfo? SelectedTool { get; }
        bool IsImperial { get; }
        bool G92Active { get; }
        double GetScaleFactor(int axis);
        double GetPosition(int axis);
        double GetG28Position(int axis);
        double GetG30Position(int axis);
        double GetG92Offset(int axis);
        CoordinateSystem GetCoordSystem(int id);
        double GetToolOffset(int axis);
    }
}
