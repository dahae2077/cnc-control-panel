/*
 * WorkOffsetSource.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-04 / Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Tokens;

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// Holds the offsets the controller reported (the <c>$#</c> response): the work coordinate system
/// offsets (G54 to G59.3) and the G28/G30 predefined positions.
/// </summary>
/// <remarks>
/// The table is written by whatever parses the controller's response — in this app the offset
/// panel — and read when a toolpath is built, which happens on a background thread, so access is
/// serialised.
/// </remarks>
public sealed class WorkOffsetSource : IWorkOffsetSource
{
    /// <summary>G54 to G59.3, plus a slot for index 0 that is never used.</summary>
    private const int CoordinateSystemCount = WorkCoordinateSystems.Count + 1;

    /// <summary>G28 and G30, plus a slot for index 0 that is never used.</summary>
    private const int PredefinedPositionCount = 3;

    private readonly Lock _gate = new();
    private readonly Point6D[] _offsets = new Point6D[CoordinateSystemCount];
    private readonly Point3D[] _predefinedPositions = new Point3D[PredefinedPositionCount];
    private bool _hasOffsets;

    /// <summary>Publish the offset of a coordinate system.</summary>
    /// <param name="coordinateSystem">1 for G54 through 9 for G59.3.</param>
    /// <param name="offset">Machine coordinates of that system's origin.</param>
    public void SetOffset(int coordinateSystem, Point3D offset) =>
        SetOffset(coordinateSystem, new Point6D { X = offset.X, Y = offset.Y, Z = offset.Z });

    /// <inheritdoc/>
    public void SetOffset(int coordinateSystem, Point6D offset)
    {
        if (coordinateSystem < 1 || coordinateSystem >= CoordinateSystemCount)
            return;

        lock (_gate)
        {
            _offsets[coordinateSystem] = offset;
            _hasOffsets = true;
        }
    }

    /// <inheritdoc/>
    public Point3D GetOffset(int coordinateSystem)
    {
        Point6D offset = GetOffset6D(coordinateSystem);

        return new Point3D(offset.X, offset.Y, offset.Z);
    }

    /// <inheritdoc/>
    public Point6D GetOffset6D(int coordinateSystem)
    {
        if (coordinateSystem < 1 || coordinateSystem >= CoordinateSystemCount)
            return default;

        lock (_gate)
            return _offsets[coordinateSystem];
    }

    /// <inheritdoc/>
    public bool HasOffsets
    {
        get
        {
            lock (_gate)
                return _hasOffsets;
        }
    }

    /// <summary>Publish a predefined position.</summary>
    /// <param name="index">1 for G28, 2 for G30.</param>
    /// <param name="position">Machine coordinates that G28/G30 return the tool to.</param>
    public void SetPredefinedPosition(int index, Point3D position)
    {
        if (index < 1 || index >= PredefinedPositionCount)
            return;

        lock (_gate)
            _predefinedPositions[index] = position;
    }

    /// <inheritdoc/>
    public Point3D GetPredefinedPosition(int index)
    {
        if (index < 1 || index >= PredefinedPositionCount)
            return default;

        lock (_gate)
            return _predefinedPositions[index];
    }
}
