/*
 * ViewerMeasurement.cs - part of ioSender Core library
 *
 * v0.01 / 2026-10-09 / Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Data;

namespace GrblPilot.Core.GCode.Viewer;

/// <summary>
/// A distance the operator has measured between two points of the toolpath, in machine coordinates.
/// </summary>
/// <remarks>
/// An open measurement — a start with no end — is a state of its own rather than a half-built one:
/// the anchor is drawn where it was taken, and everything the pointer passes over is measured against
/// it, which is what makes "how far from this corner to that one" answerable without a second click.
/// </remarks>
public readonly record struct ViewerMeasurement(Point3D Start, Point3D? End)
{
    /// <summary>True once the second point has been taken.</summary>
    public bool IsComplete => End is not null;

    /// <summary>X distance from the start to the end, in millimetres; zero while the measurement is open.</summary>
    public double DistanceX => End is { } end ? end.X - Start.X : 0d;

    /// <summary>Y distance from the start to the end, in millimetres; zero while the measurement is open.</summary>
    public double DistanceY => End is { } end ? end.Y - Start.Y : 0d;

    /// <summary>Z distance from the start to the end, in millimetres; zero while the measurement is open.</summary>
    public double DistanceZ => End is { } end ? end.Z - Start.Z : 0d;

    /// <summary>
    /// Straight-line distance between the two points, in millimetres; zero while the measurement is open.
    /// </summary>
    public double Distance => End is null
        ? 0d
        : Math.Sqrt(DistanceX * DistanceX + DistanceY * DistanceY + DistanceZ * DistanceZ);

    /// <summary>
    /// The same measurement taken against <paramref name="point"/> instead of its end, so a point the
    /// pointer is over can be measured against the anchor before the second point is taken.
    /// </summary>
    public ViewerMeasurement MeasuredTo(Point3D point) => this with { End = point };
}
