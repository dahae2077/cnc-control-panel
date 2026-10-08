/*
 * NGCExprBuiltins.cs - part of ioSender Core library
 *
 * Built-in unary function implementations for RS274/NGC expression
 * evaluation: ABS, ACOS, ASIN, ATAN, COS, EXP, FIX, FUP, LN, Round,
 * SIN, SQRT, TAN, Exists.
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
        /*! \brief Executes an unary operation: ABS, ACOS, ASIN, COS, EXP, FIX, FUP, LN, ROUND, SIN, SQRT, TAN, EXISTS

        All angle measures in the input or output are in degrees.

        \param operand pointer to the operand.
        \param operation \ref BinaryOp enum value.
        \returns #OK enum value if processed without error, appropriate \ref OpStatus enum value if not.
        */
        private OpStatus execute_unary(ref double operand, UnaryOp operation)
        {
            OpStatus status = OpStatus.OK;

            switch (operation)
            {

                case UnaryOp.ABS:
                    if (operand < 0d)
                        operand = (-1d * operand);
                    break;

                case UnaryOp.ACOS:
                    if (operand < -1d || operand > 1d)
                        status = OpStatus.ExpressionArgumentOutOfRange; // Argument to ACOS out of range
                    else
                        operand = Math.Acos(operand) * DEGRAD;
                    break;

                case UnaryOp.ASIN:
                    if (operand < -1d || operand > 1d)
                        status = OpStatus.ExpressionArgumentOutOfRange; // Argument to ASIN out of range
                    else
                        operand = Math.Asin(operand) * DEGRAD;
                    break;

                case UnaryOp.COS:
                    operand = Math.Cos(operand * RADDEG);
                    break;

                case UnaryOp.Exists:
                    // do nothing here, result for the EXISTS function is set by read_unary()
                    break;

                case UnaryOp.EXP:
                    operand = Math.Exp(operand);
                    break;

                case UnaryOp.FIX:
                    operand = Math.Floor(operand);
                    break;

                case UnaryOp.FUP:
                    operand = Math.Ceiling(operand);
                    break;

                case UnaryOp.LN:
                    if (operand <= 0d)
                        status = OpStatus.ExpressionArgumentOutOfRange; // Argument to LN out of range
                    else
                        operand = Math.Log(operand);
                    break;

                case UnaryOp.Round:
                    // Math.Round, not an int cast: the cast overflowed past the int range and
                    // handed back a wrong number for a large argument.
                    operand = Math.Round(operand, MidpointRounding.AwayFromZero);
                    break;

                case UnaryOp.SIN:
                    operand = Math.Sin(operand * RADDEG);
                    break;

                case UnaryOp.SQRT:
                    if (operand < 0d)
                        status = OpStatus.ExpressionArgumentOutOfRange; // Negative argument to SQRT
                    else
                        operand = Math.Sqrt(operand);
                    break;

                case UnaryOp.TAN:
                    operand = Math.Tan(operand * RADDEG);
                    break;

                default:
                    status = OpStatus.ExpressionUknownOp;
                    break;
            }

            return status;
        }
    }
}
