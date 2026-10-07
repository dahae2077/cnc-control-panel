/*
 * AxisFlags.cs - part of ioSender Core library
 *
 * v0.01 / 2025-06-20 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.GCode.Enums;

/// <summary>
/// Bit flags for active axes (X, Y, Z, A, B, C, U, V, W).
/// </summary>
[Flags]
public enum AxisFlags : int
{
    None = 0,
    X = 1 << 0,
    Y = 1 << 1,
    Z = 1 << 2,
    A = 1 << 3,
    B = 1 << 4,
    C = 1 << 5,
    U = 1 << 6,
    V = 1 << 7,
    W = 1 << 8,
    XY = X | Y,
    XZ = X | Z,
    XYZ = X | Y | Z,
    ABC = A | B | C,
    XYZABC = X | Y | Z | A | B | C,
    UVW = U | V | W,
    All = X | Y | Z | A | B | C | U | V | W
}

/// <summary>
/// Bit flags for IJK arc center offsets.
/// </summary>
[Flags]
public enum IJKFlags : int
{
    None = 0,
    I = 1 << 0,
    J = 1 << 1,
    K = 1 << 2,
    All = I | J | K
}

/// <summary>
/// Bit flags for threading parameters.
/// </summary>
[Flags]
public enum ThreadingFlags : int
{
    None = 0,
    R = 1 << 0,
    Q = 1 << 1,
    H = 1 << 2,
    E = 1 << 3,
    L = 1 << 4,
    All = R | Q | H | E | L
}
