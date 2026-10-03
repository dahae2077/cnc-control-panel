/*
 * NGCExprParser.cs - part of ioSender Core library
 *
 * Recursive-descent parser and precedence-climbing evaluator for
 * RS274/NGC expressions.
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

namespace GrblPilot.Core.Expressions
{
    public partial class NGCExpr
    {
        #region Precedence

        /*! \brief Returns an integer representing the precedence level of an operator.

        \param operator \ref BinaryOp enum value.
        \returns precedence level.
        */
        private int precedence(BinaryOp op)
        {
            switch (op)
            {
                case BinaryOp.RightBracket:
                    return 1;

                case BinaryOp.And2:
                case BinaryOp.ExclusiveOR:
                case BinaryOp.NotExclusiveOR:
                    return 2;

                case BinaryOp.LT:
                case BinaryOp.EQ:
                case BinaryOp.NE:
                case BinaryOp.LE:
                case BinaryOp.GE:
                case BinaryOp.GT:
                    return 3;

                case BinaryOp.Minus:
                case BinaryOp.Plus:
                    return 4;

                case BinaryOp.NoOp:
                case BinaryOp.DividedBy:
                case BinaryOp.Modulo:
                case BinaryOp.Times:
                    return 5;

                case BinaryOp.Power:
                    return 6;

                default:
                    break;
            }

            return 0;   // should never happen
        }

        #endregion

        #region Binary operations

        /*! \brief Executes the operations: /, MOD, ** (POW), *.

        \param lhs pointer to the left hand side operand and result.
        \param operation \ref BinaryOp enum value.
        \param rhs pointer to the right hand side operand.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus execute_binary1(ref double lhs, BinaryOp operation, ref double rhs)
        {
            OpStatus status = OpStatus.OK;

            switch (operation)
            {
                case BinaryOp.DividedBy:
                    if (rhs == 0d || rhs == -0d)
                        status = OpStatus.ExpressionDivideByZero; // Attempt to divide by zero
                    else
                        lhs = lhs / rhs;
                    break;

                case BinaryOp.Modulo: // always calculates a positive answer
                    lhs = (lhs % rhs);
                    if (lhs < 0d)
                        lhs = lhs + Math.Abs(rhs);
                    break;

                case BinaryOp.Power:
                    if (lhs < 0d && Math.Floor(rhs) != rhs)
                        status = OpStatus.ExpressionInvalidArgument; // Attempt to raise negative value to non-integer power
                    else
                        lhs = Math.Pow(lhs, rhs);
                    break;

                case BinaryOp.Times:
                    lhs = lhs * rhs;
                    break;

                default:
                    status = OpStatus.ExpressionUknownOp;
                    break;
            }

            return status;
        }

        /*! \brief Executes the operations: +, -, AND, OR, XOR, EQ, NE, LT, LE, GT, GE
        The RS274/NGC manual does not say what
        the calculated value of the logical operations should be. This
        function calculates either 1.0 (meaning true) or 0.0 (meaning false).
        Any non-zero input value is taken as meaning true, and only 0.0 means false.

        \param lhs pointer to the left hand side operand and result.
        \param operation \ref BinaryOp enum value.
        \param rhs pointer to the right hand side operand.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus execute_binary2(ref double lhs, BinaryOp operation, ref double rhs)
        {
            switch (operation)
            {

                case BinaryOp.And2:
                    lhs = ((lhs == 0d) || (rhs == 0d)) ? 0d : 1d;
                    break;

                case BinaryOp.ExclusiveOR:
                    lhs = (((lhs == 0d) && (rhs != 0d)) || ((lhs != 0d) && (rhs == 0d))) ? 1d : 0d;
                    break;

                case BinaryOp.Minus:
                    lhs = (lhs - rhs);
                    break;

                case BinaryOp.NotExclusiveOR:
                    lhs = ((lhs != 0d) || (rhs != 0d)) ? 1d : 0d;
                    break;

                case BinaryOp.Plus:
                    lhs = (lhs + rhs);
                    break;

                case BinaryOp.LT:
                    lhs = (lhs < rhs) ? 1d : 0d;
                    break;

                case BinaryOp.EQ:
                    {
                        double diff = lhs - rhs;
                        diff = (diff < 0d) ? -diff : diff;
                        lhs = (diff < TOLERANCE_EQUAL) ? 1d : 0d;
                    }
                    break;

                case BinaryOp.NE:
                    {
                        double diff = lhs - rhs;
                        diff = (diff < 0d) ? -diff : diff;
                        lhs = (diff >= TOLERANCE_EQUAL) ? 1d : 0d;
                    }
                    break;

                case BinaryOp.LE:
                    lhs = (lhs <= rhs) ? 1d : 0d;
                    break;

                case BinaryOp.GE:
                    lhs = (lhs >= rhs) ? 1d : 0d;
                    break;

                case BinaryOp.GT:
                    lhs = (lhs > rhs) ? 1d : 0d;
                    break;

                default:
                    return OpStatus.ExpressionUknownOp;
            }

            return OpStatus.OK;
        }

        /*! \brief Executes a binary operation.

        This just calls either execute_binary1 or execute_binary2.

        \param lhs pointer to the left hand side operand and result.
        \param operation \ref BinaryOp enum value.
        \param rhs pointer to the right hand side operand.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus execute_binary(ref double lhs, BinaryOp operation, ref double rhs)
        {
            if (operation <= BinaryOp.Binary2)
                return execute_binary1(ref lhs, operation, ref rhs);

            return execute_binary2(ref lhs, operation, ref rhs);
        }

        #endregion

        #region Expression evaluation

        /*! \brief Evaluate expression and set result if successful.

        \param line pointer to RS274/NGC code (block).
        \param pos offset into line where expression starts.
        \param value pointer to double where result is to be stored.
        \returns #OK enum value if evaluated without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus eval(string line, ref int pos, ref double value)
        {
            double[] values = new double[MAX_STACK];
            BinaryOp[] operators = new BinaryOp[MAX_STACK];
            int stack_index = 1;

            if (!(WasExpression = line[pos] == '['))
                return read_double(line, ref pos, ref value) ? OpStatus.OK : OpStatus.BadNumberFormat;

            pos++;

            OpStatus status;

            if ((status = read_real_value(line, ref pos, ref values[0])) != OpStatus.OK)
                return status;

            if ((status = NGCExprOperators.ReadOperation(line, ref pos, ref operators[0])) != OpStatus.OK)
                return status;

            for (; operators[0] != BinaryOp.RightBracket;)
            {

                if ((status = read_real_value(line, ref pos, ref values[stack_index])) != OpStatus.OK)
                    return status;

                if ((status = NGCExprOperators.ReadOperation(line, ref pos, ref operators[stack_index])) != OpStatus.OK)
                    return status;

                if (precedence(operators[stack_index]) > precedence(operators[stack_index - 1]))
                    stack_index++;
                else
                { // precedence of latest operator is <= previous precedence
                    for (; precedence(operators[stack_index]) <= precedence(operators[stack_index - 1]);)
                    {
                        if ((status = execute_binary(ref values[stack_index - 1], operators[stack_index - 1], ref values[stack_index])) != OpStatus.OK)
                            return status;

                        operators[stack_index - 1] = operators[stack_index];
                        if ((stack_index > 1) && precedence(operators[stack_index - 1]) <= precedence(operators[stack_index - 2]))
                            stack_index--;
                        else
                            break;
                    }
                }
            }

            value = values[0];

            return OpStatus.OK;
        }

        /// <summary>
        /// Public entry point: evaluate a bracketed expression starting at
        /// <paramref name="pos"/> and return its result.
        /// </summary>
        public OpStatus Eval(string line, ref int pos, out double value)
        {
            value = 0d;

            return (LastError = eval(line, ref pos, ref value));
        }

        #endregion
    }
}
