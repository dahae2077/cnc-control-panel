/*
 * INGCExpressionEvaluator.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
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

using GrblPilot.Core.Expressions;

namespace GrblPilot.Core.Expressions;

/// <summary>
/// Abstract interface for NGC expression evaluation during GCode tokenization.
/// The tokenizer uses this to parse numeric parameters (#1, #&lt;_name&gt;),
/// expressions ([...]), comments, flow control, and parameter assignments.
/// </summary>
public interface INGCExpressionEvaluator
{
    /// <summary>
    /// Whether the last call to ReadParameter encountered an expression (bracketed or #).
    /// </summary>
    bool WasExpression { get; }

    /// <summary>
    /// Human-readable description of the last error, or null if none.
    /// </summary>
    string? LastError { get; }

    /// <summary>
    /// Status code of the last operation.
    /// </summary>
    OpStatus LastStatus { get; }

    /// <summary>
    /// Read a numeric value from the current position in the line.
    /// Handles plain numbers, #-parameters, and bracket expressions [...].
    /// Advances <paramref name="pos"/> past the consumed text.
    /// </summary>
    OpStatus ReadParameter(string line, ref int pos, out double value);

    /// <summary>
    /// Read an O-word flow-control keyword (IF, ELSE, WHILE, SUB, etc.).
    /// </summary>
    OpStatus ReadFlowControl(string line, ref int pos, out FlowControl flowControl);

    /// <summary>
    /// Read a parenthesised comment starting at the current position.
    /// </summary>
    OpStatus ReadComment(string line, ref int pos, out string comment);

    /// <summary>
    /// Read and execute a parameter assignment (#1=... or #&lt;name&gt;=...).
    /// </summary>
    OpStatus ReadSetParameter(string line, ref int pos);

    /// <summary>
    /// The value of a numbered parameter (<c>#1</c>, <c>#24</c>) as the program's store holds it.
    /// </summary>
    /// <param name="number">Parameter number.</param>
    /// <remarks>
    /// A parameter no block has set reads as zero. A macro call needs this pair to pass its arguments
    /// in — and to hand the caller's own values back when it returns.
    /// </remarks>
    double GetNumberedParameter(int number);

    /// <summary>
    /// Set a numbered parameter, as a block that assigns one does.
    /// </summary>
    /// <param name="number">Parameter number.</param>
    /// <param name="value">Value to give it.</param>
    void SetNumberedParameter(int number, double value);

    /// <summary>
    /// Return true if the text at the current position indicates the start
    /// of an expression or parameter dereference.
    /// </summary>
    bool IsStartOfExpression(string line, int pos);
}
