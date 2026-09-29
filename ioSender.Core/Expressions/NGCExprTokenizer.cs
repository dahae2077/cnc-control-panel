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

namespace ioSender.Core.Expressions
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

        /*! \brief Reads a binary operation out of the line
        starting at the index given by the pos offset. If a valid one is found, the
        value of operation is set to the symbolic value for that operation.

        \param line pointer to RS274/NGC code (block).
        \param pos offset into line where expression starts.
        \param operation pointer to \ref BinaryOp enum value.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus read_operation(string line, ref int pos, ref BinaryOp operation)
        {
            char c = line[pos];
            OpStatus status = OpStatus.OK;

            pos++;

            switch (c)
            {
                case '+':
                    operation = BinaryOp.Plus;
                    break;

                case '-':
                    operation = BinaryOp.Minus;
                    break;

                case '/':
                    operation = BinaryOp.DividedBy;
                    break;

                case '*':
                    if (line[pos] == '*')
                    {
                        operation = BinaryOp.Power;
                        pos++;
                    }
                    else
                        operation = BinaryOp.Times;
                    break;

                case ']':
                    operation = BinaryOp.RightBracket;
                    break;

                case 'A':
                    if (line.Substring(pos).StartsWith("ND"))
                    {
                        operation = BinaryOp.And2;
                        pos += 2;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with A
                    break;

                case 'M':
                    if (line.Substring(pos).StartsWith("OD"))
                    {
                        operation = BinaryOp.Modulo;
                        pos += 2;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with M
                    break;

                case 'R':
                    if (line[pos] == 'R')
                    {
                        operation = BinaryOp.NotExclusiveOR;
                        pos++;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with R
                    break;

                case 'X':
                    if (line.Substring(pos).StartsWith("OR"))
                    {
                        operation = BinaryOp.ExclusiveOR;
                        pos += 2;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with X
                    break;

                /* relational operators */
                case 'E':
                    if (line[pos] == 'Q')
                    {
                        operation = BinaryOp.EQ;
                        pos++;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with E
                    break;

                case 'N':
                    if (line[pos] == 'E')
                    {
                        operation = BinaryOp.NE;
                        pos++;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with N
                    break;

                case 'G':
                    if (line[pos] == 'E')
                    {
                        operation = BinaryOp.GE;
                        pos++;
                    }
                    else if (line[pos] == 'T')
                    {
                        operation = BinaryOp.GT;
                        pos++;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with G
                    break;

                case 'L':
                    if (line[pos] == 'E')
                    {
                        operation = BinaryOp.LE;
                        pos++;
                    }
                    else if (line[pos] == 'T')
                    {
                        operation = BinaryOp.LT;
                        pos++;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with L
                    break;

                default:
                    status = OpStatus.ExpressionUknownOp; // Unknown operation name
                    break;
            }

            return status;
        }

        /*! \brief Reads the name of an unary operation out of the line
        starting at the index given by the pos offset. If a valid one is found, the
        value of operation is set to the symbolic value for that operation.

        \param line pointer to RS274/NGC code (block).
        \param pos offset into line where expression starts.
        \param operation pointer to \ref UnaryOp enum value.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus read_operation_unary(string line, ref int pos, ref UnaryOp operation)
        {
            char c = line[pos];
            OpStatus status = OpStatus.OK;

            pos++;

            switch (c)
            {
                case 'A':
                    if (line.Substring(pos).StartsWith("BS"))
                    {
                        operation = UnaryOp.ABS;
                        pos += 2;
                    }
                    else if (line.Substring(pos).StartsWith("COS"))
                    {
                        operation = UnaryOp.ACOS;
                        pos += 3;
                    }
                    else if (line.Substring(pos).StartsWith("SIN"))
                    {
                        operation = UnaryOp.ASIN;
                        pos += 3;
                    }
                    else if (line.Substring(pos).StartsWith("TAN"))
                    {
                        operation = UnaryOp.ATAN;
                        pos += 3;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp;
                    break;

                case 'C':
                    if (line.Substring(pos).StartsWith("OS"))
                    {
                        operation = UnaryOp.COS;
                        pos += 2;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp;
                    break;

                case 'E':
                    if (line.Substring(pos).StartsWith("XP"))
                    {
                        operation = UnaryOp.EXP;
                        pos += 2;
                    }
                    else if (line.Substring(pos).StartsWith("XISTS"))
                    {
                        operation = UnaryOp.Exists;
                        pos += 5;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp;
                    break;

                case 'F':
                    if (line.Substring(pos).StartsWith("IX"))
                    {
                        operation = UnaryOp.FIX;
                        pos += 2;
                    }
                    else if (line.Substring(pos).StartsWith("UP"))
                    {
                        operation = UnaryOp.FUP;
                        pos += 2;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp;
                    break;

                case 'L':
                    if (line[pos] == 'N')
                    {
                        operation = UnaryOp.LN;
                        pos++;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp;
                    break;

                case 'R':
                    if (line.Substring(pos).StartsWith("OUND"))
                    {
                        operation = UnaryOp.Round;
                        pos += 4;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp;
                    break;

                case 'S':
                    if (line.Substring(pos).StartsWith("IN"))
                    {
                        operation = UnaryOp.SIN;
                        pos += 2;
                    }
                    else if (line.Substring(pos).StartsWith("QRT"))
                    {
                        operation = UnaryOp.SQRT;
                        pos += 3;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp;
                    break;

                case 'T':
                    if (line.Substring(pos).StartsWith("AN"))
                    {
                        operation = UnaryOp.TAN;
                        pos += 2;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp;
                    break;

                default:
                    status = OpStatus.ExpressionUknownOp;
                    break;
            }

            return status;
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

            if ((status = read_operation_unary(line, ref pos, ref operation)) == OpStatus.OK)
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
            char c = line[pos], c1;

            if (c == '\0')
                return OpStatus.ExpressionSyntaxError; // No characters found when reading real value

            OpStatus status;

            c1 = pos == line.Length ? '\0' : line[pos + 1];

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

                if (line[end] == '>' && line[++end] == '=')
                {
                    string param = line.Substring(pos, end - pos - 1);
                    pos = ++end;
                    ReadParameter(line, ref pos, out value);
                    SetNamedParameter(param, value);
                }
            }
            else
            {
                double param;
                if ((status = ReadParameter(line, ref pos, out param)) == OpStatus.OK)
                {
                    if (line[pos] == '=')
                    {
                        pos++;
                        ReadParameter(line, ref pos, out value);
                        SetNumberedParameter((int)param, value);
                    }
                }
            }

            return status;
        }

        #endregion
    }
}
