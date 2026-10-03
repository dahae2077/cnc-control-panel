/*
 * GCodeWordFlags.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 *
 * Derived from CNC Core GCodeParser.cs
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

namespace GrblPilot.Core.GCode.Parsing;

/// <summary>
/// Bit flags for every letter-word that can appear in a GCode block.
/// The bit positions match the original CNC Core parser ordering
/// (Dollar=0, A=1, ..., Z=26).
/// </summary>
[Flags]
public enum WordFlags : int
{
    None   = 0,
    Dollar = 1 << 0,
    A      = 1 << 1,
    B      = 1 << 2,
    C      = 1 << 3,
    I      = 1 << 4,
    J      = 1 << 5,
    K      = 1 << 6,
    D      = 1 << 7,
    E      = 1 << 8,
    F      = 1 << 9,
    G      = 1 << 10,
    H      = 1 << 11,
    L      = 1 << 12,
    M      = 1 << 13,
    N      = 1 << 14,
    O      = 1 << 15,
    P      = 1 << 16,
    Q      = 1 << 17,
    R      = 1 << 18,
    S      = 1 << 19,
    T      = 1 << 20,
    U      = 1 << 21,
    V      = 1 << 22,
    W      = 1 << 23,
    X      = 1 << 24,
    Y      = 1 << 25,
    Z      = 1 << 26
}

/// <summary>
/// Raw value store for a single GCode block during parsing.
/// Holds all letter-word values extracted from the text before they
/// are interpreted as commands and tokens.
/// </summary>
public class GCValues
{
    /// <summary>X,Y,Z,A,B,C,U,V,W axis values indexed 0–8.</summary>
    public double[] XYZ = new double[9];

    /// <summary>I,J,K arc-center offsets indexed 0–2.</summary>
    public double[] IJK = new double[3];

    public double D;
    public double E;
    public double F;
    public double P;
    public double Q;
    public double R;
    public double S;
    public double M;     // M-code value (may be fractional for G65 macro call)
    public uint   N;     // Line / sequence number
    public int    H;     // Tool length offset index
    public int    T;     // Tool number
    public int    L;     // Repeat count / G10 sub-command
    public int    O;     // O-word (flow control)
    public int    Dollar; // $ value

    // Convenience accessors so the same array slots can be addressed by letter

    public double X { get => XYZ[0]; set => XYZ[0] = value; }
    public double Y { get => XYZ[1]; set => XYZ[1] = value; }
    public double Z { get => XYZ[2]; set => XYZ[2] = value; }
    public double A { get => XYZ[3]; set => XYZ[3] = value; }
    public double B { get => XYZ[4]; set => XYZ[4] = value; }
    public double C { get => XYZ[5]; set => XYZ[5] = value; }
    public double U { get => XYZ[6]; set => XYZ[6] = value; }
    public double V { get => XYZ[7]; set => XYZ[7] = value; }
    public double W { get => XYZ[8]; set => XYZ[8] = value; }

    public double I { get => IJK[0]; set => IJK[0] = value; }
    public double J { get => IJK[1]; set => IJK[1] = value; }
    public double K { get => IJK[2]; set => IJK[2] = value; }

    /// <summary>Zero out all values to prepare for the next block.</summary>
    public void Clear()
    {
        D = E = F = P = Q = R = S = 0d;
        M = 0d;
        N = 0;
        H = T = L = O = Dollar = 0;
        for (int i = 0; i < XYZ.Length; i++)
            XYZ[i] = 0d;
        for (int i = 0; i < IJK.Length; i++)
            IJK[i] = 0d;
    }
}
