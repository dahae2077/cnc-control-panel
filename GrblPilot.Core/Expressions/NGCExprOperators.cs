/*
 * NGCExprOperators.cs - part of ioSender Core library
 *
 * Binary and unary operator lexing for RS274/NGC expressions.
 *
 * Extracted from NGCExprTokenizer.cs so that each file stays within the
 * project's 500 line limit. Behaviour is unchanged.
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
    /// <summary>
    /// Lexes binary and unary operators out of an NGC expression.
    /// </summary>
    internal static class NGCExprOperators
    {
        /*! \brief Reads a binary operation out of the line
        starting at the index given by the pos offset. If a valid one is found, the
        value of operation is set to the symbolic value for that operation.

        \param line pointer to RS274/NGC code (block).
        \param pos offset into line where expression starts.
        \param operation pointer to \ref BinaryOp enum value.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        /// <summary>
        /// Advance <paramref name="pos"/> past whitespace. NGC expressions are
        /// normally written with spaces around the keyword operators
        /// ("[#1 GT 5]"), so every reader has to tolerate them.
        /// </summary>
        internal static void SkipWhiteSpace(string line, ref int pos)
        {
            while (pos < line.Length - 1 && char.IsWhiteSpace(line[pos]))
                pos++;
        }

        internal static OpStatus ReadOperation(string line, ref int pos, ref BinaryOp operation)
        {
            SkipWhiteSpace(line, ref pos);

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

                case 'O':
                    // "OR" - was mis-cased as 'R' expecting "RR", so the operator
                    // could never be matched.
                    if (line[pos] == 'R')
                    {
                        operation = BinaryOp.NotExclusiveOR;
                        pos++;
                    }
                    else
                        status = OpStatus.ExpressionUknownOp; // Unknown operation name starting with O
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
        internal static OpStatus ReadOperationUnary(string line, ref int pos, ref UnaryOp operation)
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

    }
}
