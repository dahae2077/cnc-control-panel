/*
 * GrblAxisUtils.cs - part of ioSender Core library
 *
 * Axis index / letter / flag conversions.
 *
 * Extracted from GrblFirmwareInfo.cs so that each file stays within the
 * project's 500 line limit. Behaviour is unchanged.
 *
 * v0.01 / 2025-09-30 / Io Engineering (Terje Io)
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

namespace GrblPilot.Core.Grbl;

/// <summary>
/// Axis index / letter / flag conversions.
/// Each conversion accepts an explicit axis-letter set; when omitted the default
/// <see cref="GrblConstants.AXISLETTERS"/> is used. Callers that want the axis set
/// reported by the controller pass <c>GrblFirmwareInfo.AxisLetters</c>.
/// </summary>
public static class GrblAxisUtils
{
    /// <summary>Convert an axis index to its letter.</summary>
    public static string AxisIndexToLetter(int index, string? axisLetters = null)
    {
        return (axisLetters ?? GrblConstants.AXISLETTERS).Substring(index, 1);
    }

    /// <summary>Convert an axis letter to its index.</summary>
    public static int AxisLetterToIndex(string letter, string? axisLetters = null)
    {
        return (axisLetters ?? GrblConstants.AXISLETTERS).IndexOf(letter, StringComparison.Ordinal);
    }

    /// <summary>Convert an axis letter to its index.</summary>
    public static int AxisLetterToIndex(char letter, string? axisLetters = null)
    {
        return (axisLetters ?? GrblConstants.AXISLETTERS).IndexOf(letter);
    }

    /// <summary>Convert an axis index to its <see cref="AxisFlags"/> value.</summary>
    public static AxisFlags AxisIndexToFlag(int index)
    {
        return (AxisFlags)(1 << index);
    }

    /// <summary>Convert an axis letter to its <see cref="AxisFlags"/> value.</summary>
    public static AxisFlags AxisLetterToFlag(string letter, string? axisLetters = null)
    {
        return (AxisFlags)(1 << (axisLetters ?? GrblConstants.AXISLETTERS).IndexOf(letter, StringComparison.Ordinal));
    }

    /// <summary>Convert an axis letter to its <see cref="AxisFlags"/> value.</summary>
    public static AxisFlags AxisLetterToFlag(char letter, string? axisLetters = null)
    {
        return (AxisFlags)(1 << (axisLetters ?? GrblConstants.AXISLETTERS).IndexOf(letter));
    }
}