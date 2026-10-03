/*
 * OriginType.cs - part of ioSender Core library
 *
 * Defines origin anchor points for GCode rotation and other
 * coordinate-transform operations.
 *
 * v0.01 / 2025-07-15 / Io Engineering (Terje Io)
 */

/*
Copyright (c) 2025, Io Engineering (Terje Io)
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

namespace GrblPilot.Core.Machine;

/// <summary>
/// Origin anchor points used for GCode coordinate-transform
/// operations such as rotation and mirroring.
/// </summary>
public enum OriginType
{
    /// <summary>No origin selected.</summary>
    None,

    /// <summary>Top-left corner (A).</summary>
    A,

    /// <summary>Top-right corner (B).</summary>
    B,

    /// <summary>Bottom-right corner (C).</summary>
    C,

    /// <summary>Bottom-left corner (D).</summary>
    D,

    /// <summary>Center of the bounding box.</summary>
    Center,

    /// <summary>Midpoint of top edge (A–B).</summary>
    AB,

    /// <summary>Midpoint of right edge (A–D).</summary>
    AD,

    /// <summary>Midpoint of bottom edge (C–B).</summary>
    CB,

    /// <summary>Midpoint of left edge (C–D).</summary>
    CD
}
