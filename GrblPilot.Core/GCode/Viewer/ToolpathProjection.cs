/*
 * ToolpathProjection.cs - part of ioSender Core library
 *
 * v0.03 / 2026-10-09 / Io Engineering (Terje Io)
 */

/*
BSD 3-Clause License

Copyright (c) 2017-2025, Io Engineering (Terje Io)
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

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Screen-space line buffers produced by <see cref="ToolpathProjector"/>, one per move
/// type plus the executed prefix, the moves that leave the machine's travel, and the move the
/// operator has picked.
/// <para>
/// Each buffer holds pixel pairs — x1, y1, x2, y2 — which is exactly the layout a
/// line-list draw call wants, so the renderer can hand the array over without copying.
/// Buffers grow to fit and are reused across frames, so a drag does not allocate.
/// </para>
/// </summary>
public sealed class ToolpathProjection
{
    private const int InitialCapacity = 1024;

    private float[] _cut = new float[InitialCapacity];
    private float[] _rapid = new float[InitialCapacity];
    private float[] _retract = new float[InitialCapacity];
    private float[] _executed = new float[InitialCapacity];
    private float[] _outside = new float[InitialCapacity];
    private float[] _picked = new float[InitialCapacity];

    private int _cutLength;
    private int _rapidLength;
    private int _retractLength;
    private int _executedLength;
    private int _outsideLength;
    private int _pickedLength;

    /// <summary>Cutting moves (G1/G2/G3/G5/G33/G76) as pixel pairs.</summary>
    public float[] Cut => _cut;

    /// <summary>Used length of <see cref="Cut"/>, always a multiple of four.</summary>
    public int CutLength => _cutLength;

    /// <summary>Rapid moves (G0) as pixel pairs.</summary>
    public float[] Rapid => _rapid;

    /// <summary>Used length of <see cref="Rapid"/>.</summary>
    public int RapidLength => _rapidLength;

    /// <summary>Canned-cycle retracts as pixel pairs.</summary>
    public float[] Retract => _retract;

    /// <summary>Used length of <see cref="Retract"/>.</summary>
    public int RetractLength => _retractLength;

    /// <summary>
    /// Segments the controller has already executed, drawn as an overlay in the highlight
    /// colour. Empty unless the projection was given an executed count.
    /// </summary>
    public float[] Executed => _executed;

    /// <summary>Used length of <see cref="Executed"/>.</summary>
    public int ExecutedLength => _executedLength;

    /// <summary>
    /// Moves that leave the machine's travel, drawn over the path in the alarm colour. Empty
    /// unless the projection was given the machine's travel (see <see cref="TravelLimits"/>).
    /// </summary>
    public float[] Outside => _outside;

    /// <summary>Used length of <see cref="Outside"/>.</summary>
    public int OutsideLength => _outsideLength;

    /// <summary>
    /// The move whose program line the operator has picked in the program listing, drawn over everything
    /// else so it can be found on the path. Empty unless the projection was given a line to pick.
    /// </summary>
    public float[] Picked => _picked;

    /// <summary>Used length of <see cref="Picked"/>.</summary>
    public int PickedLength => _pickedLength;

    /// <summary>True when anything is visible in the current view.</summary>
    public bool HasContent =>
        _cutLength > 0 || _rapidLength > 0 || _retractLength > 0
        || _executedLength > 0 || _outsideLength > 0 || _pickedLength > 0;

    /// <summary>Drop the contents but keep the buffers, so the next frame reuses them.</summary>
    public void Clear()
    {
        _cutLength = 0;
        _rapidLength = 0;
        _retractLength = 0;
        _executedLength = 0;
        _outsideLength = 0;
        _pickedLength = 0;
    }

    public void AddCut(float x1, float y1, float x2, float y2) =>
        Add(ref _cut, ref _cutLength, x1, y1, x2, y2);

    public void AddRapid(float x1, float y1, float x2, float y2) =>
        Add(ref _rapid, ref _rapidLength, x1, y1, x2, y2);

    public void AddRetract(float x1, float y1, float x2, float y2) =>
        Add(ref _retract, ref _retractLength, x1, y1, x2, y2);

    public void AddExecuted(float x1, float y1, float x2, float y2) =>
        Add(ref _executed, ref _executedLength, x1, y1, x2, y2);

    public void AddOutside(float x1, float y1, float x2, float y2) =>
        Add(ref _outside, ref _outsideLength, x1, y1, x2, y2);

    public void AddPicked(float x1, float y1, float x2, float y2) =>
        Add(ref _picked, ref _pickedLength, x1, y1, x2, y2);

    private static void Add(ref float[] buffer, ref int length, float x1, float y1, float x2, float y2)
    {
        if (length + 4 > buffer.Length)
            Array.Resize(ref buffer, Math.Max(buffer.Length * 2, length + 4));

        buffer[length] = x1;
        buffer[length + 1] = y1;
        buffer[length + 2] = x2;
        buffer[length + 3] = y2;
        length += 4;
    }
}
