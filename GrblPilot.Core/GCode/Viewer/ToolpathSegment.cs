/*
 * ToolpathSegment.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-21 / Io Engineering (Terje Io)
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

using GrblPilot.Core.GCode.Tokens;

/// <summary>
/// Type of a toolpath segment for classification during rendering.
/// </summary>
public enum ToolpathMoveType
{
    /// <summary>No movement.</summary>
    None,
    /// <summary>Cutting feed move (G1, G2, G3, G5, etc.).</summary>
    Cut,
    /// <summary>Rapid positioning move (G0).</summary>
    Rapid,
    /// <summary>Retract move (canned cycle retraction).</summary>
    Retract
}

/// <summary>
/// A single line segment in a rendered toolpath.
/// Carries start/end points and the move classification so the
/// renderer can assign colours and line styles.
/// </summary>
public readonly struct ToolpathSegment
{
    /// <summary>Segment start point in machine coordinates.</summary>
    public Point3D Start { get; }

    /// <summary>Segment end point in machine coordinates.</summary>
    public Point3D End { get; }

    /// <summary>Move classification.</summary>
    public ToolpathMoveType Type { get; }

    /// <summary>Original line number from GCode source (0 if unknown).</summary>
    public uint LineNumber { get; }

    public ToolpathSegment(Point3D start, Point3D end,
                           ToolpathMoveType type = ToolpathMoveType.Cut,
                           uint lineNumber = 0)
    {
        Start = start;
        End = end;
        Type = type;
        LineNumber = lineNumber;
    }

    public override string ToString()
        => $"[{Type}] ({Start.X:F3},{Start.Y:F3},{Start.Z:F3}) → ({End.X:F3},{End.Y:F3},{End.Z:F3}) Ln:{LineNumber}";
}
