/*
 * NGCExprTokenizer.cs - part of ioSender Core library
 *
 * Lexical analysis (tokenization) for RS274/NGC expressions.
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

namespace GrblPilot.Core.Expressions
{
    public partial class NGCExpr
    {
        #region Tokenization

        private bool read_double(string line, ref int pos, ref double value)
        {
            int start = pos, end = pos;

            if ("+-.".IndexOf(line[end]) >= 0)
                end++;

            while (end < line.Length && (char.IsDigit(line[end]) || line[end] == '.'))
                end++;

            pos = end;

            return end > start && double.TryParse(line.Substring(start, end - start), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        }

        /*! \brief Reads the value out of a parameter of the line, starting at the
        index given by the pos offset.

        According to the RS274/NGC manual [NCMS, p. 62], the characters following
        # may be any "parameter expression". Thus, the following are legal
        and mean the same thing (the value of the parameter whose number is
        stored in parameter 2):
          ##2
          #[#2]

        Parameter setting is done in parallel, not sequentially. For example
        if #1 is 5 before the line "#1=10 #2=#1" is read, then after the line
        is is executed, #1 is 10 and #2 is 5. If parameter setting were done
        sequentially, the value of #2 would be 10 after the line was executed.

        \param line pointer to RS274/NGC code (block).
        \param pos offset into line where expression starts.
        \param value pointer to double where result is to be stored.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus read_parameter(string line, ref int pos, ref double value, bool check)
        {
            OpStatus status = OpStatus.BadNumberFormat;

            if (line[pos] == '#')
            {
                pos++;

                if (line[pos] == '<')
                {
                    int end = ++pos;

                    while (end < line.Length && line[end] != '>')
                        end++;

                    if (line[end] == '>')
                    {
                        if (GetNamedParameter(line.Substring(pos, end - pos), out value))
                            status = OpStatus.OK;
                        pos = end + 1;
                    }
                }
                else if (read_double(line, ref pos, ref value))
                {
                    if (GetNumberedParameter((int)value, out value))
                        status = OpStatus.OK;
                }
            }

            return status;
        }

        /*! \brief Reads a slash and the second argument to the ATAN function,
        starting at the index given by the pos offset. Then it computes the value
        of the ATAN operation applied to the two arguments.

        \param line pointer to RS274/NGC code (block).
        \param pos offset into line where expression starts.
        \param value pointer to double where result is to be stored.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus read_atan(string line, ref int pos, ref double value)
        {
            double argument2 = 0d;

            if (line[pos] != '/')
                return OpStatus.ExpressionSyntaxError; // Slash missing after first ATAN argument

            pos++;

            if (line[pos] != '[')
                return OpStatus.ExpressionSyntaxError; // Left bracket missing after slash with ATAN;

            OpStatus status;

            if ((status = eval(line, ref pos, ref argument2)) == OpStatus.OK)
                value = Math.Atan2(value, argument2) * DEGRAD;  /* value in radians, convert to degrees */

            return status;
        }

        /*! \brief Reads the value out of an unary operation of the line, starting at the
        index given by the pos offset. The ATAN operation is
        handled specially because it is followed by two arguments.

        \param line pointer to RS274/NGC code (block).
        \param pos offset into line where expression starts.
        \param value pointer to double where result is to be stored.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus read_unary(string line, ref int pos, ref double value)
        {
            OpStatus status;
            UnaryOp operation = UnaryOp.NoOp;

            if ((status = NGCExprOperators.ReadOperationUnary(line, ref pos, ref operation)) == OpStatus.OK)
            {
                if (line[pos] != '[')
                    status = OpStatus.ExpressionSyntaxError; // Left bracket missing after unary operation name

                else
                {
                    if (operation == UnaryOp.Exists)
                    {
                        int len = line.Substring(++pos).IndexOf(']');

                        if (len > 0 && line[pos] == '#' && line[pos + 1] == '<')
                        {
                            value = NamedParameterExists(line.Substring(pos + 2, len - 3)) ? 1d : 0d;
                            pos += len + 1;
                        }
                        else
                            status = OpStatus.ExpressionSyntaxError;
                    }
                    else if ((status = eval(line, ref pos, ref value)) == OpStatus.OK)
                    {
                        if (operation == UnaryOp.ATAN)
                            status = read_atan(line, ref pos, ref value);
                        else
                            status = execute_unary(ref value, operation);
                    }
                }
            }

            return status;
        }

        /*! \brief Reads a real value out of the line, starting at the
        index given by the pos offset. The value may be a number, a parameter
        value, a unary function, or an expression. It calls one of four
        other readers, depending upon the first character.

        \param line pointer to RS274/NGC code (block).
        \param pos offset into line where expression starts.
        \param value pointer to double where result is to be stored.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus read_real_value(string line, ref int pos, ref double value)
        {
            NGCExprOperators.SkipWhiteSpace(line, ref pos);

            // The original walked a C string and stopped at its terminating NUL; a C# string has none,
            // so the end of the line is the end of the text. Reading past it used to throw instead of
            // reporting — which a program with a broken expression would do to whoever read it.
            if (pos >= line.Length)
                return OpStatus.ExpressionSyntaxError; // No characters found when reading real value

            char c = line[pos];
            char c1 = pos + 1 < line.Length ? line[pos + 1] : '\0';

            OpStatus status;

            if (c == '[')
                status = eval(line, ref pos, ref value);
            else if (c == '#')
                status = read_parameter(line, ref pos, ref value, false);
            else if (c == '+' && c1 != '\0' && char.IsDigit(c1) && c1 != '.')
            {
                pos++;
                status = read_real_value(line, ref pos, ref value);
            }
            else if (c == '-' && c1 != '\0' && !char.IsDigit(c1) && c1 != '.')
            {
                pos++;
                status = read_real_value(line, ref pos, ref value);
                value = -value;
            }
            else if ((c >= 'A') && (c <= 'Z'))
                status = read_unary(line, ref pos, ref value);
            else
                status = (read_double(line, ref pos, ref value) ? OpStatus.OK : OpStatus.BadNumberFormat);

            if (double.IsNaN(value))
                status = OpStatus.ExpressionInvalidResult; // Calculation resulted in 'not a number'
            else if (double.IsInfinity(value))
                status = OpStatus.ExpressionInvalidResult; // Calculation resulted in 'not a number'

            return status;
        }

        #endregion

        #region PublicInterface

        public OpStatus ReadParameter(string line, ref int pos, out double value)
        {
            char c = line[pos];

            value = 0d;
            WasExpression = true;
            LastError = OpStatus.OK;

            if (c == '#')
            {
                pos++;

                if (line[pos] == '<')
                {
                    int end = ++pos;

                    while (end < line.Length && line[end] != '>')
                        end++;

                    if (line[end] == '>')
                    {
                        if (!GetNamedParameter(line.Substring(pos, end - pos), out value))
                            LastError = OpStatus.BadNumberFormat;
                        pos = end + 1;
                    }
                    else
                        LastError = OpStatus.BadNumberFormat;
                }
                else if (read_double(line, ref pos, ref value))
                {
                    if (!GetNumberedParameter((int)value, out value))
                        LastError = OpStatus.BadNumberFormat;
                }
                else
                    LastError = OpStatus.BadNumberFormat;

            }
            else if (c == '[')
                LastError = eval(line, ref pos, ref value);
            else
            {
                WasExpression = false;

                if (!read_double(line, ref pos, ref value))
                    value = double.NaN;
            }

            return LastError;
        }

        public OpStatus ReadFlowControl(string line, ref int pos, out FlowControl flowControl)
        {
            flowControl = FlowControl.NoOp;
            WasExpression = true;
            LastError = OpStatus.OK;
            int end = pos;

            while (end < line.Length && !(line[end] == '[' || line[end] == '(' || line[end] == ';'))
                end++;

            string stmnt = line.Substring(pos, end - pos).ToUpper();

            if (!Enum.TryParse(stmnt, out flowControl))
                LastError = OpStatus.ExpressionSyntaxError;

            pos = end - (end < line.Length ? 1 : 0);

            return LastError;
        }

        public OpStatus ReadComment(string line, ref int pos, out string comment)
        {
            comment = string.Empty;

            int end = pos + 1;

            while (end < line.Length && line[end] != ')')
                end++;

            comment = line.Substring(pos, end - pos + 1);

            pos = end + 1;

            return (LastError = line[end] == ')' ? OpStatus.OK : OpStatus.BadComment);
        }

        public OpStatus ReadSetParameter(string line, ref int pos)
        {
            double value;
            OpStatus status = OpStatus.BadNumberFormat;

            if (line[++pos] == '<')
            {
                int end = ++pos;

                while (end < line.Length && line[end] != '>')
                    end++;

                if (end < line.Length)
                {
                    string param = line.Substring(pos, end - pos);
                    pos = end + 1;
                    NGCExprOperators.SkipWhiteSpace(line, ref pos);

                    if (pos < line.Length && line[pos] == '=')
                    {
                        pos++;
                        NGCExprOperators.SkipWhiteSpace(line, ref pos);
                        ReadParameter(line, ref pos, out value);
                        SetNamedParameter(param, value);
                        status = OpStatus.OK;
                    }
                }
            }
            else
            {
                double param;
                if ((status = ReadParameter(line, ref pos, out param)) != OpStatus.OK)
                    return status;

                // A block writes the assignment with spaces around the '=' ("#1 = 5"). Reading the
                // word and stopping at the space left the assignment unread: the parameter kept its
                // old value, or took the NaN a failed read hands back.
                NGCExprOperators.SkipWhiteSpace(line, ref pos);

                if (pos >= line.Length || line[pos] != '=')
                    return OpStatus.BadNumberFormat;   // a parameter read, not an assignment

                pos++;
                NGCExprOperators.SkipWhiteSpace(line, ref pos);
                ReadParameter(line, ref pos, out value);
                SetNumberedParameter((int)param, value);

                return status = OpStatus.OK;
            }

            return status;
        }

        #endregion
    }
}
