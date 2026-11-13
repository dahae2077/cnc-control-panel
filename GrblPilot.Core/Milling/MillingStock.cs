/*
 * MillingStock.cs - part of ioSender Core library
 *
 * The block the part is cut out of.
 *
 * v0.01 / 2026-11-14 / Io Engineering (Terje Io)
 */

namespace GrblPilot.Core.Milling;

/// <summary>
/// The stock the operator has clamped, measured in millimetres.
/// </summary>
/// <remarks>
/// X0 Y0 is the stock's left-front corner and Z0 is its top face — the convention the generator and the
/// preview already work in. The thickness is what stops a depth that would cut through the block, and
/// what the console uses to say "총 깊이가 소재 두께보다 깊습니다".
/// </remarks>
public sealed record MillingStock
{
    /// <summary>Size along X, in millimetres.</summary>
    public required double Width { get; init; }

    /// <summary>Size along Y, in millimetres.</summary>
    public required double Height { get; init; }

    /// <summary>Thickness along Z, in millimetres.</summary>
    public required double Thickness { get; init; }

    /// <summary>Whether the stock has the three positive sizes a job needs.</summary>
    public bool IsValid => Width > 0 && Height > 0 && Thickness > 0;
}
