/*
 * NGCExprAst.cs - part of ioSender Core library
 *
 * AST node types and enums for RS274/NGC expression evaluation.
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

namespace GrblPilot.Core.Expressions
{
    /// <summary>
    /// Binary operators for RS274/NGC expressions.
    /// </summary>
    public enum BinaryOp
    {
        NoOp = 0,
        DividedBy,
        Modulo,
        Power,
        Times,
        Binary2 = Times,
        And2,
        ExclusiveOR,
        Minus,
        NotExclusiveOR,
        Plus,
        RightBracket,
        RelationalFirst,
        LT = RelationalFirst,
        EQ,
        NE,
        LE,
        GE,
        GT,
        RelationalLast = GT,
    }

    /// <summary>
    /// Unary (built-in function) operators.
    /// </summary>
    public enum UnaryOp
    {
        NoOp = 0,
        ABS,
        ACOS,
        ASIN,
        ATAN,
        COS,
        EXP,
        FIX,
        FUP,
        LN,
        Round,
        SIN,
        SQRT,
        TAN,
        Exists
    }

    /// <summary>
    /// Flow-control keywords recognised in G-code blocks.
    /// </summary>
    public enum FlowControl
    {
        NoOp = 0,
        IF,
        ELSEIF,
        ELSE,
        ENDIF,
        DO,
        CONTINUE,
        BREAK,
        WHILE,
        ENDWHILE,
        REPEAT,
        ENDREPEAT,
        SUB,
        ENDSUB,
        CALL,
        RETURN,
        ALARM,
        ERROR
    }

    /// <summary>
    /// Pre-defined named parameters accessible via #&lt;_name&gt; syntax.
    /// </summary>
    public enum NamedParam
    {
        vmajor,
        vminor,
        line,
        motion_mode,
        plane,
        ccomp,
        metric,
        imperial,
        absolute,
        incremental,
        inverse_time,
        units_per_minute,
        units_per_rev,
        coord_system,
        tool_offset,
        retract_r_plane,
        retract_old_z,
        spindle_rpm_mode,
        spindle_css_mode,
        ijk_absolute_mode,
        lathe_diameter_mode,
        lathe_radius_mode,
        spindle_on,
        spindle_cw,
        mist,
        flood,
        speed_override,
        feed_override,
        adaptive_feed,
        feed_hold,
        feed,
        rpm,
        x,
        y,
        z,
        a,
        b,
        c,
        u,
        v,
        w,
        abs_x,
        abs_y,
        abs_z,
        abs_a,
        abs_b,
        abs_c,
        abs_u,
        abs_v,
        abs_w,
        current_tool,
        current_pocket,
        selected_tool,
        selected_pocket,
        call_level,
        probe_state,
        probe2_state,
        toolsetter_state,
        active_probe,
        homed_state,
        homed_axes,
        tool_table_size,
        free_memory,
        NGCParamLast
    }

    /// <summary>
    /// Status codes returned by expression operations.
    /// </summary>
    public enum OpStatus
    {
        OK = 0,
        ExpressionDivideByZero,
        ExpressionInvalidArgument,
        ExpressionUknownOp,
        ExpressionArgumentOutOfRange,
        BadNumberFormat,
        ExpressionSyntaxError,
        GcodeUnsupportedCommand,
        ExpressionInvalidResult,
        BadComment
    }

    /// <summary>
    /// Descriptor for a range of read-only numbered parameters.
    /// </summary>
    public struct NgcRoParam
    {
        public int Min, Max;
        public Func<int, double> Call;

        public NgcRoParam(int min, int max, Func<int, double> fn)
        {
            Min = min;
            Max = max;
            Call = fn;
        }
    }
}
