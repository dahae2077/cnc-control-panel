/*
 * NGCExpressionEvaluator.cs - part of ioSender Core library
 *
 * Parameter store and read-only parameter accessors for the RS274/NGC
 * expression evaluator.
 *
 * v0.01 / 2026-06-19 / Io Engineering (Terje Io)
 *
 * Derived from CNC Core NGCExpr.cs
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

using System;
using System.Collections.Generic;
using System.Globalization;
using GrblPilot.Core.GCode;
using GrblPilot.Core.GCode.Enums;
using GrblPilot.Core.GCode.Viewer;

namespace GrblPilot.Core.Expressions
{
    public partial class NGCExpr
    {
        private const int MAX_STACK = 7;
        private const double TOLERANCE_EQUAL = 0.001d;
        private const double DEGRAD = 57.29577951d;
        private const double RADDEG = 0.0174532925d;

        // Per instance, not static: the read-only parameter callbacks below are
        // instance methods, so a shared list would make every NGCExpr read those
        // parameters (#5061 probe position, #5420 work position, ...) from
        // whichever instance happened to be constructed first. Keeping it static
        // also made the lazy population below racy when two evaluators were
        // constructed concurrently (List.Add threw ArgumentOutOfRangeException).
        private readonly List<NgcRoParam> ro_param = new List<NgcRoParam>();
        private IMachine machine;
        private readonly IToolLengthSource? toolTable;
        private Dictionary<string, double> paramNamed = new Dictionary<string, double>();
        private Dictionary<int, double> paramNumbered = new Dictionary<int, double>();

        /// <summary>An evaluator with no tool table: every table-sized parameter reads zero.</summary>
        public NGCExpr(IMachine machine)
            : this(machine, null)
        {
        }

        /// <param name="toolTable">
        /// The operator's tool table, when the app has one — the tools panel's, or Core's empty
        /// default. <c>#&lt;_tool_table_size&gt;</c> counts it; the controller never reports it.
        /// </param>
        public NGCExpr(IMachine machine, IToolLengthSource? toolTable)
        {
            this.machine = machine;
            this.toolTable = toolTable;

            ro_param.Add(new NgcRoParam(5061, 5069, probe_coord));          // LinuxCNC
            ro_param.Add(new NgcRoParam(5070, 5070, probe_result));         // LinuxCNC
            ro_param.Add(new NgcRoParam(5161, 5169, g28_home));
            ro_param.Add(new NgcRoParam(5181, 5189, g30_home));
            ro_param.Add(new NgcRoParam(5191, 5199, scaling_factors));      // Mach3
            ro_param.Add(new NgcRoParam(5210, 5210, g92_offset_applied));   // LinuxCNC
            ro_param.Add(new NgcRoParam(5211, 5219, g92_offset));
            ro_param.Add(new NgcRoParam(5220, 5220, coord_system));
            ro_param.Add(new NgcRoParam(5221, 5230, coord_system_offset));
            ro_param.Add(new NgcRoParam(5241, 5250, coord_system_offset));
            ro_param.Add(new NgcRoParam(5261, 5270, coord_system_offset));
            ro_param.Add(new NgcRoParam(5281, 5290, coord_system_offset));
            ro_param.Add(new NgcRoParam(5301, 5310, coord_system_offset));
            ro_param.Add(new NgcRoParam(5321, 5330, coord_system_offset));
            ro_param.Add(new NgcRoParam(5341, 5350, coord_system_offset));
            ro_param.Add(new NgcRoParam(5361, 5370, coord_system_offset));
            ro_param.Add(new NgcRoParam(5381, 5390, coord_system_offset));
            ro_param.Add(new NgcRoParam(5399, 5399, m66_result));           // LinuxCNC
            ro_param.Add(new NgcRoParam(5400, 5400, tool_number));          // LinuxCNC
            ro_param.Add(new NgcRoParam(5401, 5409, tool_offset));          // LinuxCNC
            ro_param.Add(new NgcRoParam(5420, 5428, work_position));        // LinuxCNC
        }

        public bool WasExpression { get; private set; }
        public OpStatus LastError { get; private set; } = OpStatus.OK;

        #region NumberedParameters

        public double GetNumberedParameter(int id)
        {
            double val = 0d;
            if (id >= 5060)
            {
                foreach (var param in ro_param)
                {
                    if (id >= param.Min && id <= param.Max)
                    {
                        val = param.Call(id);
                        break;
                    }
                }
            }
            else
                paramNumbered.TryGetValue(id, out val);

            return val;
        }

        public bool GetNumberedParameter(int id, out double value)
        {
            value = GetNumberedParameter(id);

            return !double.IsNaN(value);
        }

        public void SetNumberedParameter(int id, double val)
        {
            if (id <= 5060)
            {
                if (paramNumbered.ContainsKey(id))
                    paramNumbered.Remove(id);

                paramNumbered.Add(id, val);
            }
        }

        // Numbered parameters accessors

        private double probe_coord(int id)
        {
            // #5061..#5069: where the last probe stopped, one axis, as the controller reported it.
            // Zero until a probe has reported.
            return machine.GetProbePosition(id % 10 - 1);
        }
        private double probe_result(int id)
        {
            // #5070: 1 when the last probe that reported tripped. The id is only the tail of the
            // range — there is one result to give.
            return machine.ProbeSucceeded ? 1d : 0d;
        }
        private double g28_home(int id)
        {
            return machine.GetG28Position(id % 10 - 1);
        }
        private double g30_home(int id)
        {
            return machine.GetG30Position(id % 10 - 1);
        }
        private double g92_offset_applied(int id)
        {
            return machine.G92Active ? 1d : 0d;
        }
        private double scaling_factors(int id)
        {
            return machine.GetScaleFactor(id % 10 - 1);
        }
        private double g92_offset(int id)
        {
            return machine.GetG92Offset(id % 10 - 1);
        }
        private double coord_system(int id)
        {
            return machine.CoordSystem;
        }
        private double coord_system_offset(int id)
        {
            double value = 0.0f;
            int axis = id % 10;

            id = (id - 5220 - axis - (id == 0 ? 10 : 0)) / 20;

            // Any axis the machine reports, not just the three GrblInfo allowed: the value comes
            // from the report alone, so an axis nothing reported stays zero.
            if (axis > 0)
            {
                CoordinateSystem data = machine.GetCoordSystem(id);
                value = data.Values[axis - 1];
            }

            return value;
        }
        private double m66_result(int id)
        {
            // #5399: what M66 (wait on a digital input) returned. grbl/grblHAL has no M66, so
            // nothing ever sets this and every reading is -1 — the value a failed M66 leaves behind
            // in LinuxCNC. A program gating on "ok" reads no, rather than a 0 that would look like
            // success.
            return -1d;
        }
        private double tool_number(int id)
        {
            return machine.Tool;
        }
        private double tool_offset(int id)
        {
            return machine.GetToolOffset(id % 10 - 1);
        }
        private double work_position(int id)
        {
            return machine.GetPosition(id % 10 - 1);
        }
        #endregion

        #region NamedParameters

        public double GetNamedParameter(NamedParam param)
        {
            double value = 0d;

            switch (param)
            {
                case NamedParam.vmajor:
                    value = 1d;
                    break;

                case NamedParam.vminor:
                    value = 1d;
                    break;

                case NamedParam.line:
                    value = machine.Line;
                    break;

                case NamedParam.motion_mode:
                    value = (double)machine.MotionMode;
                    break;

                case NamedParam.plane:
                    value = 170d + (double)machine.Plane * 10d;
                    break;

                case NamedParam.ccomp:
                    value = 400d;
                    break;

                case NamedParam.metric:
                    value = machine.IsImperial ? 0d : 1d;
                    break;

                case NamedParam.imperial:
                    value = machine.IsImperial ? 1d : 0d;
                    break;

                case NamedParam.absolute:
                    value = machine.DistanceMode == DistanceMode.Absolute ? 1d : 0d;
                    break;

                case NamedParam.incremental:
                    value = machine.DistanceMode == DistanceMode.Incremental ? 1d : 0d;
                    break;

                case NamedParam.inverse_time:
                    value = machine.FeedRateMode == FeedRateMode.InverseTime ? 1d : 0d;
                    break;

                case NamedParam.units_per_minute:
                    value = machine.FeedRateMode == FeedRateMode.UnitsPerMin ? 1d : 0d;
                    break;

                case NamedParam.units_per_rev:
                    value = machine.FeedRateMode == FeedRateMode.UnitsPerRev ? 1d : 0d;
                    break;

                case NamedParam.coord_system:
                    value = 540d + (machine.CoordSystem == 0 ? 0 : (machine.CoordSystem <= 6 ? (machine.CoordSystem - 1) * 10 : 44 + machine.CoordSystem));
                    break;

                case NamedParam.tool_offset:
                    value = machine.ToolLengthOffset == ToolLengthOffset.Cancel ? 0d : 1d;
                    break;

                case NamedParam.retract_r_plane:
                    value = machine.RetractOldZ ? 0d : 1d;
                    break;

                case NamedParam.retract_old_z:
                    value = machine.RetractOldZ ? 1d : 0d;
                    break;

                case NamedParam.spindle_rpm_mode:
                    value = machine.SpindleRpmMode ? 1d : 0d;
                    break;

                case NamedParam.spindle_css_mode:
                    value = machine.SpindleRpmMode ? 0d : 1d;
                    break;

                case NamedParam.ijk_absolute_mode:
                    value = machine.IJKMode == IJKMode.Absolute ? 1d : 0d;
                    break;

                case NamedParam.lathe_diameter_mode:
                    value = machine.LatheMode != LatheMode.Radius ? 1d : 0d;
                    break;

                case NamedParam.lathe_radius_mode:
                    value = machine.LatheMode == LatheMode.Radius ? 1d : 0d;
                    break;

                case NamedParam.spindle_on:
                    value = machine.SpindleState != SpindleState.Off ? 1d : 0d;
                    break;

                case NamedParam.spindle_cw:
                    value = machine.SpindleState == SpindleState.CW ? 1d : 0d;
                    break;

                case NamedParam.mist:
                    value = machine.CoolantState.HasFlag(CoolantState.Mist) ? 1d : 0d;
                    break;

                case NamedParam.flood:
                    value = machine.CoolantState.HasFlag(CoolantState.Flood) ? 1d : 0d;
                    break;

                case NamedParam.speed_override:
                    value = machine.SpindleOverride;
                    break;

                case NamedParam.feed_override:
                    value = machine.FeedOverride;
                    break;

                case NamedParam.adaptive_feed:
                    // grbl/grblHAL has no adaptive feed (M52). The parameter exists for LinuxCNC
                    // compatibility and is always off.
                    value = 0d;
                    break;

                case NamedParam.feed_hold:
                    value = machine.FeedHold ? 1d : 0d;
                    break;

                case NamedParam.feed:
                    value = machine.Feedrate;
                    break;

                case NamedParam.rpm:
                    value = machine.SpindleRPM;
                    break;

                case NamedParam.x:
                case NamedParam.y:
                case NamedParam.z:
                case NamedParam.a:
                case NamedParam.b:
                case NamedParam.c:
                    value = machine.GetPosition(param - NamedParam.x);
                    break;

                case NamedParam.abs_x:
                case NamedParam.abs_y:
                case NamedParam.abs_z:
                case NamedParam.abs_a:
                case NamedParam.abs_b:
                case NamedParam.abs_c:
                case NamedParam.abs_u:
                case NamedParam.abs_v:
                case NamedParam.abs_w:
                    // Absolute (G53) machine position. This model is machine-centric, so it is the
                    // same source #<_x> reads here; the LinuxCNC split of work vs. absolute does
                    // not apply to a controller whose program coordinates are machine coordinates.
                    value = machine.GetPosition(param - NamedParam.abs_x);
                    break;

                case NamedParam.u:
                case NamedParam.v:
                case NamedParam.w:
                    // U/V/W follow X/Y/Z/A/B/C in the enum, so the same base gives the axis index.
                    value = machine.GetPosition(param - NamedParam.x);
                    break;

                case NamedParam.current_tool:
                    value = machine.Tool;
                    break;

                case NamedParam.selected_tool:
                    // Tool codes come from the controller; a non-numeric code must
                    // not abort evaluation of the surrounding expression.
                    value = machine.SelectedTool != null &&
                            double.TryParse(machine.SelectedTool.Code, NumberStyles.Float,
                                            CultureInfo.InvariantCulture, out double toolCode)
                        ? toolCode
                        : -1d;
                    break;

                // This app's tool table is keyed by tool number, not by pocket (see
                // IToolLengthSource), so there is no pocket these two could name. They keep
                // LinuxCNC's "none" values rather than inventing one.
                case NamedParam.current_pocket:
                    value = 0d;
                    break;

                case NamedParam.selected_pocket:
                    value = -1d;
                    break;

                case NamedParam.homed_state:
                    value = machine.HomedState == Protocol.HomedState.Homed ? 1d : 0d;
                    break;

                case NamedParam.homed_axes:
                    value = machine.HomedAxes;
                    break;

                // The controller reports nothing for these. Each answers with a defined neutral value
                // rather than 'not a number': NaN made every expression naming one silently false, so
                // a program gating on it read "no" instead of seeing a fault.
                case NamedParam.call_level:
                    value = 0d; // the program's flow belongs to the controller, not to this evaluator
                    break;

                case NamedParam.probe_state:
                case NamedParam.probe2_state:
                case NamedParam.toolsetter_state:
                case NamedParam.active_probe:
                    value = 0d; // no probe is active; a probe is reported as [PRB:…], not as state
                    break;

                case NamedParam.tool_table_size:
                    // The operator's table is the app's own data, not the controller's; the tools
                    // panel supplies it through the same source the viewer reads for G43 H….
                    value = toolTable?.GetToolLengths()?.Count ?? 0;
                    break;

                case NamedParam.free_memory:
                    value = 0d; // no controller reports a free-memory figure over the link
                    break;

                default:
                    value = double.NaN;
                    break;
            }

            return value;
        }

        public double GetNamedParameter(string name)
        {
            NamedParam param;
            double value = 0d;

            name = name.ToLower();
            if (name.StartsWith("_") && Enum.TryParse(name.Substring(1), out param))
                value = GetNamedParameter(param);
            else if (!paramNamed.TryGetValue(name, out value))
                value = double.NaN;

            return value;
        }

        public bool GetNamedParameter(string name, out double value)
        {
            value = GetNamedParameter(name);

            return !double.IsNaN(value);
        }

        public void SetNamedParameter(string name, double val)
        {
            name = name.ToLower();

            if (paramNamed.ContainsKey(name))
                paramNamed.Remove(name);

            paramNamed.Add(name, val);
        }

        public bool NamedParameterExists(string name)
        {
            return paramNamed.ContainsKey(name.ToLower());
        }

        #endregion
    }
}
