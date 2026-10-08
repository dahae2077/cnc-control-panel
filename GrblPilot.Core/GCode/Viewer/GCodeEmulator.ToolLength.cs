/*
 * GCodeEmulator.ToolLength.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2026, Io Engineering (Terje Io)
All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this
   list of conditions and the following disclaimer.

2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.

3. Neither the name of the copyright holder nor the names of its
   contributors may be used to endorse or promote products derived from
   this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE ARE
DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY,
OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY OUT OF THE USE
OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
*/

using System.Collections.Generic;
using GrblPilot.Core.GCode.Tokens;

using GrblPilot.Core.GCode.Enums;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// The tool length offset a program applies: <c>G43</c> (the length the tool table holds for the
/// tool its H word names), <c>G43.1</c>/<c>G43.2</c> (the offset the block itself carries in axis
/// words) and <c>G49</c> (cancel).
/// </summary>
/// <remarks>
/// A tool length offset says where the tool tip is, so a program's Z names the work's surface
/// instead of wherever the tool happens to hang. The table is the app's own data
/// (see <see cref="SetToolLength"/>): the controller reports its work coordinate systems, not the
/// lengths of the tools. Applying an offset never moves the tool — the program position is
/// re-read in the shifted frame, exactly as selecting a coordinate system or cancelling a G92 does.
/// </remarks>
public partial class GCodeEmulator
{
    /// <summary>Length offset of each tool the table holds, in millimetres, by tool number.</summary>
    private readonly Dictionary<int, double> _toolLengths = new();

    /// <summary>
    /// Store a tool's length offset, so a program's <c>G43 H…</c> applies what the operator's tool
    /// table says.
    /// </summary>
    /// <param name="toolNumber">Tool number the program names with its H word.</param>
    /// <param name="length">Length offset in millimetres, the unit the rest of the app uses.</param>
    /// <remarks>Table data rather than run state: it outlives the reset a run begins with.</remarks>
    public void SetToolLength(int toolNumber, double length)
    {
        if (toolNumber <= 0)
            return;

        _toolLengths[toolNumber] = length;
    }

    /// <summary>G43: apply the length the table holds for the tool the block names.</summary>
    /// <param name="tool">Tool number from the block's H word; 0 (no H word) applies nothing.</param>
    private void ApplyToolLength(int tool)
    {
        double length = _toolLengths.TryGetValue(tool, out double stored) ? stored : 0d;

        // The table is in millimetres while the emulator works in the program's own numbers, so the
        // offset is converted as it enters — at the units in force when the block was read.
        SetToolOffset(_plane.AxisLinear(), length / _unitFactor);
    }

    /// <summary>
    /// G43.1/G43.2: the offset is in the block's own axis words — G43.1 sets it, G43.2 adds to it.
    /// </summary>
    private void ApplyDynamicToolLength(GCToolOffsets cmd)
    {
        int axis = _plane.AxisLinear();

        if (!cmd.AxisFlags.HasFlag(GCodeTokenHelper.AxisFlag[axis]))
            return;

        double value = cmd.Command == Commands.G43_2
            ? _toolOffsets[axis] + cmd.Values[axis]
            : cmd.Values[axis];

        SetToolOffset(axis, value);
    }

    /// <summary>G49: cancel the tool length offset. The tool stays where it is.</summary>
    private void ClearToolLength()
    {
        for (int i = 0; i < _toolOffsets.Length; i++)
            _toolOffsets[i] = 0d;

        UpdateProgramPosition();
    }

    /// <summary>
    /// Write one axis of the tool length offset and re-read the program position, so the tool does
    /// not move: what changes is where the program's numbers sit in the machine frame.
    /// </summary>
    private void SetToolOffset(int axis, double value)
    {
        _toolOffsets[axis] = value;
        UpdateProgramPosition();
    }
}
